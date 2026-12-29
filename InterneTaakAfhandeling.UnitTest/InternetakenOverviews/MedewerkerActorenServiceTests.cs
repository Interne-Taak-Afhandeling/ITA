using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.Services.Actors;
using InterneTaakAfhandeling.Web.Server.Features.InternetakenOverviews.AllInternetakenOverview;

namespace InterneTaakAfhandeling.UnitTest.InternetakenOverviews;

[TestClass]
public class MedewerkerActorenServiceTests
{
    private static Actor CreateActor(Guid uuid, string? naam) => new() { Uuid = uuid.ToString(), Naam = naam, SoortActor = SoortActor.medewerker };

    [TestMethod]
    public async Task SearchAsync_ActorsWithTheSameName_AreGroupedIntoOneMedewerker()
    {
        var actor26 = Guid.NewGuid();
        var actor196 = Guid.NewGuid();
        var service = new MedewerkerActorenService(new FakeActorService(
            CreateActor(actor26, "ismail ozgen"),
            CreateActor(actor196, "Ismail  Ozgen ")));

        var result = await service.SearchAsync("ozg");

        var medewerker = result.Single();
        CollectionAssert.AreEquivalent(new[] { actor26, actor196 }, medewerker.ActorUuids.ToArray());
    }

    [TestMethod]
    public async Task SearchAsync_DifferentNames_AreSeparateMedewerkers_AndSorted()
    {
        var service = new MedewerkerActorenService(new FakeActorService(
            CreateActor(Guid.NewGuid(), "Piet Ozgen"),
            CreateActor(Guid.NewGuid(), "Ismail Ozgen"),
            CreateActor(Guid.NewGuid(), "Ismail Ozgen-Jansen")));

        var result = await service.SearchAsync("ozgen");

        CollectionAssert.AreEqual(new[] { "Ismail Ozgen", "Ismail Ozgen-Jansen", "Piet Ozgen" }, result.Select(x => x.Naam).ToArray());
    }

    [TestMethod]
    public async Task SearchAsync_IgnoresActorsWithoutName()
    {
        var service = new MedewerkerActorenService(new FakeActorService(
            CreateActor(Guid.NewGuid(), null),
            CreateActor(Guid.NewGuid(), "  ")));

        var result = await service.SearchAsync("ozg");

        Assert.AreEqual(0, result.Count);
    }

    private class FakeActorService(params Actor[] actors) : IActorService
    {
        public Task<Actor> GetActorAsync(string? uuid) => throw new NotImplementedException();
        public Task<Actor?> QueryActorAsync(ActorQuery query) => throw new NotImplementedException();
        public Task<IReadOnlyList<Actor>> SearchActorsByNaamAsync(string naam, SoortActor soortActor, int maxResults = 50)
            => Task.FromResult<IReadOnlyList<Actor>>(actors);
    }
}
