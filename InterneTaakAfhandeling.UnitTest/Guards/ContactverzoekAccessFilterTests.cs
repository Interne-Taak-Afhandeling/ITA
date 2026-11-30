using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace InterneTaakAfhandeling.UnitTest.Guards;

[TestClass]
public class ContactverzoekAccessFilterTests
{
    private sealed class FakeGuardService : IContactverzoekAutorisatieGuardService
    {
        public List<string> Calls { get; } = [];
        public bool Deny { get; set; }

        private Task Record(string call)
        {
            Calls.Add(call);
            return Deny ? throw new GeenToegangException("denied") : Task.CompletedTask;
        }

        public Task GuardAgainstGeenLidVanAfdelingOfGroepAsync(Internetaak internetaak, ITAUser user) =>
            Record($"taak-object:{internetaak.Uuid}");

        public Task GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid internetaakId, ITAUser user) =>
            Record($"taak:{internetaakId}");

        public Task GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(Guid klantcontactId, ITAUser user) =>
            Record($"klantcontact:{klantcontactId}");

        public Task GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync(string internetaakNummer, ITAUser user) =>
            Record($"taak-nummer:{internetaakNummer}");

        public Task GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync(string klantcontactNummer, ITAUser user) =>
            Record($"klantcontact-nummer:{klantcontactNummer}");

        public Task GuardAgainstGeenToegangTotAfdelingOfGroepAsync(string afdelingOfGroepNaam, ITAUser user) =>
            Record($"afdeling:{afdelingOfGroepNaam}");
    }

    private sealed class Body(Guid id) : IContactverzoekRequest
    {
        public Guid InterneTaakId { get; } = id;
    }

    private sealed class Query(string? naam) : IAfdelingOfGroepRequest
    {
        public string? NaamActor { get; } = naam;
    }

    private static readonly ITAUser User = new()
    {
        ObjectregisterMedewerkerId = "m", Name = "n", Email = "e", IsLoggedIn = true
    };

    private static ActionExecutingContext Context(
        AccessTarget? target,
        Dictionary<string, string>? route = null,
        object? argument = null)
    {
        var descriptor = new ActionDescriptor
        {
            EndpointMetadata = target == null ? [] : [new ContactverzoekAccessAttribute(target.Value)]
        };

        var routeData = new RouteData();
        foreach (var (k, v) in route ?? [])
        {
            routeData.Values[k] = v;
        }

        var actionContext = new ActionContext(new DefaultHttpContext(), routeData, descriptor);
        var arguments = new Dictionary<string, object?>();
        if (argument != null)
        {
            arguments["arg"] = argument;
        }

        return new ActionExecutingContext(actionContext, [], arguments, new object());
    }

    private static async Task<bool> Run(FakeGuardService guard, ActionExecutingContext context)
    {
        var nextCalled = false;
        await new ContactverzoekAccessFilter(guard, User).OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });
        return nextCalled;
    }

    [TestMethod]
    public async Task RouteId_IsChecked()
    {
        var id = Guid.NewGuid();
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.Internetaak, new() { ["internetaakId"] = id.ToString() });

        Assert.IsTrue(await Run(guard, context));
        CollectionAssert.AreEqual(new[] { $"taak:{id}" }, guard.Calls);
    }

    [TestMethod]
    public async Task RouteIdNamedId_IsChecked()
    {
        var id = Guid.NewGuid();
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.Internetaak, new() { ["id"] = id.ToString() });

        await Run(guard, context);
        CollectionAssert.AreEqual(new[] { $"taak:{id}" }, guard.Calls);
    }

    [TestMethod]
    public async Task BodyId_IsChecked()
    {
        var id = Guid.NewGuid();
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.Internetaak, argument: new Body(id));

        await Run(guard, context);
        CollectionAssert.AreEqual(new[] { $"taak:{id}" }, guard.Calls);
    }

    [TestMethod]
    public async Task KlantcontactId_IsChecked()
    {
        var id = Guid.NewGuid();
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.Klantcontact, new() { ["klantcontactId"] = id.ToString() });

        await Run(guard, context);
        CollectionAssert.AreEqual(new[] { $"klantcontact:{id}" }, guard.Calls);
    }

    [TestMethod]
    public async Task InternetaakNummer_IsChecked()
    {
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.InternetaakNummer, new() { ["internetaakNummer"] = "1234" });

        Assert.IsTrue(await Run(guard, context));
        CollectionAssert.AreEqual(new[] { "taak-nummer:1234" }, guard.Calls);
    }

    [TestMethod]
    public async Task KlantcontactNummer_IsChecked()
    {
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.KlantcontactNummer, new() { ["nummer"] = "KC-5678" });

        Assert.IsTrue(await Run(guard, context));
        CollectionAssert.AreEqual(new[] { "klantcontact-nummer:KC-5678" }, guard.Calls);
    }

    [TestMethod]
    public async Task AfdelingOfGroep_IsChecked()
    {
        var guard = new FakeGuardService();
        var context = Context(AccessTarget.AfdelingOfGroep, argument: new Query("Burgerzaken"));

        await Run(guard, context);
        CollectionAssert.AreEqual(new[] { "afdeling:Burgerzaken" }, guard.Calls);
    }

    [TestMethod]
    public async Task WithoutAttribute_PassesThroughWithoutCheck()
    {
        var guard = new FakeGuardService();
        var context = Context(null);

        Assert.IsTrue(await Run(guard, context));
        Assert.AreEqual(0, guard.Calls.Count);
    }

    [TestMethod]
    public async Task DeniedAccess_DoesNotRunTheAction()
    {
        var guard = new FakeGuardService { Deny = true };
        var context = Context(AccessTarget.Internetaak, new() { ["id"] = Guid.NewGuid().ToString() });
        var nextCalled = false;

        await Assert.ThrowsExceptionAsync<GeenToegangException>(async () =>
            nextCalled = await Run(guard, context));

        Assert.IsFalse(nextCalled);
    }

    [TestMethod]
    [DataRow(AccessTarget.Internetaak)]
    [DataRow(AccessTarget.Klantcontact)]
    [DataRow(AccessTarget.InternetaakNummer)]
    [DataRow(AccessTarget.KlantcontactNummer)]
    [DataRow(AccessTarget.AfdelingOfGroep)]
    public async Task UnresolvableId_DeniesAccess_FailClosed(AccessTarget target)
    {
        var guard = new FakeGuardService();
        var context = Context(target, new() { ["id"] = "geen-guid", ["klantcontactId"] = "geen-guid" });

        await Assert.ThrowsExceptionAsync<GeenToegangException>(() => Run(guard, context));
        Assert.AreEqual(0, guard.Calls.Count);
    }
}
