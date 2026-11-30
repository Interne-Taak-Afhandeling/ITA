using System.Reflection;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace InterneTaakAfhandeling.UnitTest.Guards;

[TestClass]
public class ContactverzoekAccessCoverageTests
{
    private static readonly string[] ContactverzoekRoutes = ["api/internetaken", "api/klantcontacten"];

    private sealed record ControllerAction(MethodInfo Method, string Route)
    {
        public override string ToString() => $"{Method.DeclaringType!.Name}.{Method.Name} ({Route})";
    }

    private static IEnumerable<ControllerAction> Actions() =>
        typeof(ContactverzoekAccessFilter).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(m => (Method: m, Http: m.GetCustomAttributes<HttpMethodAttribute>().FirstOrDefault()))
            .Where(x => x.Http != null)
            .Select(x =>
            {
                var klasseRoute = x.Method.DeclaringType!.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
                var route = $"{klasseRoute}/{x.Http!.Template}".Trim('/');
                return new ControllerAction(x.Method, route);
            });

    private static IEnumerable<ControllerAction> ContactverzoekActions() =>
        Actions().Where(a => ContactverzoekRoutes.Any(r => a.Route.StartsWith(r, StringComparison.OrdinalIgnoreCase)));

    private static bool IsBeheerderOnly(MethodInfo m) =>
        m.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(m.DeclaringType!.GetCustomAttributes<AuthorizeAttribute>())
            .Any(a => a.Policy == FunctioneelBeheerderPolicy.Name);
    
    [TestMethod]
    public void EveryActionOnContactverzoekRoutes_DeclaresAccess()
    {
        var withoutAccess = ContactverzoekActions()
            .Where(a => a.Method.GetCustomAttribute<ContactverzoekAccessAttribute>() == null
                        && a.Method.GetCustomAttribute<ContactverzoekAccessNotRequiredAttribute>() == null
                        && !IsBeheerderOnly(a.Method))
            .Select(a => a.ToString())
            .ToList();

        Assert.AreEqual(0, withoutAccess.Count,
            "Add [ContactverzoekAccess(AccessTarget.…)] (or an explicit [ContactverzoekAccessNotRequired(\"reason\")]) to: " +
            string.Join(", ", withoutAccess));
    }

    [TestMethod]
    public void AccessNotRequired_AlwaysHasAReason()
    {
        var withoutReason = Actions()
            .Where(a => a.Method.GetCustomAttribute<ContactverzoekAccessNotRequiredAttribute>() is { } attr
                        && string.IsNullOrWhiteSpace(attr.Reason))
            .Select(a => a.ToString());

        Assert.AreEqual(0, withoutReason.Count());
    }

    [TestMethod]
    public void ActionWithAttribute_HasAnIdTheFilterCanFind()
    {
        var unresolvable = new List<string>();

        foreach (var action in Actions())
        {
            var attr = action.Method.GetCustomAttribute<ContactverzoekAccessAttribute>();
            if (attr == null)
            {
                continue;
            }

            var parameters = action.Method.GetParameters().Select(p => p.ParameterType).ToList();
            var route = action.Route.ToLowerInvariant();

            var resolvable = attr.Target switch
            {
                AccessTarget.Internetaak => route.Contains("{internetaakid") || route.Contains("{id:") || route.Contains("{id}")
                                           || parameters.Any(t => typeof(IContactverzoekRequest).IsAssignableFrom(t)),
                AccessTarget.Klantcontact => route.Contains("{klantcontactid"),
                AccessTarget.InternetaakNummer => route.Contains("{internetaaknummer"),
                AccessTarget.KlantcontactNummer => route.Contains("{nummer"),
                AccessTarget.AfdelingOfGroep => parameters.Any(t => typeof(IAfdelingOfGroepRequest).IsAssignableFrom(t)),
                _ => false
            };

            if (!resolvable)
            {
                unresolvable.Add(action.ToString());
            }
        }

        Assert.AreEqual(0, unresolvable.Count, "No resolvable id for: " + string.Join(", ", unresolvable));
    }
}
