using System.Reflection;

namespace InterneTaakAfhandeling.UnitTest.Guards;

// Minimal strict test double for an interface: only the methods that are
// configured may be called, any other call fails the test. Every call is recorded.
public class StrictFake : DispatchProxy
{
    private Dictionary<string, Func<object?[], object?>> _implementations = [];

    public List<string> Calls { get; } = [];

    public static T Create<T>(params (string Method, Func<object?[], object?> Implementation)[] implementations) where T : class
    {
        var proxy = Create<T, StrictFake>();
        ((StrictFake)(object)proxy)._implementations = implementations.ToDictionary(i => i.Method, i => i.Implementation);
        return proxy;
    }

    public static StrictFake CallsOf<T>(T fake) where T : class => (StrictFake)(object)fake;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var name = targetMethod!.Name;
        Calls.Add(name);

        return _implementations.TryGetValue(name, out var implementation)
            ? implementation(args ?? [])
            : throw new InvalidOperationException($"Unexpected call to {name}");
    }
}
