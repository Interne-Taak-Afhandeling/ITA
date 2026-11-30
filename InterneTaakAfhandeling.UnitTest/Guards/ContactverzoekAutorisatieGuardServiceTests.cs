using InterneTaakAfhandeling.Common.ApiClients.ObjectApi;
using InterneTaakAfhandeling.Common.ApiClients.ObjectApi.Models;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Common.Services.Actors;
using InterneTaakAfhandeling.Common.Services.Internetaken;
using InterneTaakAfhandeling.Common.Services.Klantcontacten;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using Microsoft.Extensions.Logging.Abstractions;

namespace InterneTaakAfhandeling.UnitTest.Guards;

// Tests the afdeling/groep rule itself: a user may access a contactverzoek only when they are a functioneel
// beheerder or belong to an afdeling/groep the contactverzoek is assigned to.
// The upstream services are strict fakes, so a lookup the rule should not make fails the test.
[TestClass]
public class ContactverzoekAutorisatieGuardServiceTests
{
    private const string Afdeling = "Burgerzaken";
    private const string OtherAfdeling = "Zorg";
    private const string NoAccessMessage = "Je hebt geen toegang tot dit contactverzoek.";
    private const string NoAccessAfdelingMessage = "Je hebt geen toegang tot deze afdeling of groep.";

    // ---- test data --------------------------------------

    private static ITAUser User(bool beheerder = false) => new()
    {
        ObjectregisterMedewerkerId = "medewerker@example.com",
        Name = "Test",
        Email = "medewerker@example.com",
        IsLoggedIn = true,
        HasFunctioneelBeheerderAccess = beheerder
    };

    private static Actor AfdelingActor(string naam) => NewActor(naam, KnownAfdelingIdentificators.CodeObjecttypeAfdeling);
    private static Actor GroepActor(string naam) => NewActor(naam, KnownGroepIdentificators.CodeObjecttypeGroep);
    private static Actor MedewerkerActor(string naam) => NewActor(naam, "mdw");

    private static Actor NewActor(string naam, string codeObjecttype) => new()
    {
        Uuid = Guid.NewGuid().ToString(),
        Naam = naam,
        Actoridentificator = new()
        {
            ObjectId = naam,
            CodeObjecttype = codeObjecttype,
            CodeRegister = "obj",
            CodeSoortObjectId = "idf"
        }
    };

    private static Internetaak Taak(params Actor[] actoren) => new()
    {
        Uuid = Guid.NewGuid().ToString(),
        Url = "http://openklant/internetaken/x",
        ToegewezenAanActoren = [.. actoren]
    };

    // The user as registered in the Objects.
    private static List<MedewerkerObjectData> Registered(string[]? afdelingen = null, string[]? groepen = null) =>
    [
        new()
        {
            Afdelingen = afdelingen?.Select(a => new MedewerkerAfdeling { Afdelingnaam = a }).ToList(),
            Groepen = groepen?.Select(g => new MedewerkerGroep { Groepsnaam = g }).ToList()
        }
    ];

    private static async Task AssertDenied(Task action, string message = NoAccessMessage)
    {
        var exception = await Assert.ThrowsExceptionAsync<GeenToegangException>(() => action);
        Assert.AreEqual(message, exception.Message);
    }

    // Builds the service on strict fakes: only the data a test passes in can be looked up.
    // `Taken` are served by id with actor references only (as OpenKlant does) and their actors by uuid;
    // `QueryResult` is returned by the query by nummer with the actors already resolved.
    private sealed class Fixture
    {
        public List<InterneTaakQuery> Queries { get; } = [];
        public IObjectApiClient ObjectApi { get; }
        public IInternetaakService InternetaakService { get; }
        public IActorService ActorService { get; }
        public IKlantcontactService KlantcontactService { get; }
        public ContactverzoekAutorisatieGuardService Service { get; }

        public Fixture(
            List<MedewerkerObjectData>? medewerkers = null,
            Internetaak[]? taken = null,
            List<Internetaak>? queryResult = null,
            Klantcontact? klantcontact = null)
        {
            ObjectApi = StrictFake.Create<IObjectApiClient>(medewerkers == null
                ? []
                : [(nameof(IObjectApiClient.GetMedewerkersByIdentificatie), _ => Task.FromResult(medewerkers))]);

            var internetaakImplementations = new List<(string, Func<object?[], object?>)>();
            var actoren = new Dictionary<string, Actor>();
            if (taken != null)
            {
                var byId = taken.ToDictionary(t => Guid.Parse(t.Uuid));
                foreach (var actor in taken.SelectMany(t => t.ToegewezenAanActoren ?? []))
                {
                    actoren[actor.Uuid] = actor;
                }

                internetaakImplementations.Add((nameof(IInternetaakService.GetInternetaakByIdAsync), a =>
                {
                    var taak = byId[(Guid)a[0]!];
                    return Task.FromResult(new Internetaak
                    {
                        Uuid = taak.Uuid,
                        Url = taak.Url,
                        ToegewezenAanActoren = taak.ToegewezenAanActoren?.Select(r => new Actor { Uuid = r.Uuid }).ToList()
                    });
                }));
            }

            if (queryResult != null)
            {
                internetaakImplementations.Add((nameof(IInternetaakService.QueryInterneTakenAsync), a =>
                {
                    Queries.Add((InterneTaakQuery)a[0]!);
                    return Task.FromResult(queryResult);
                }));
            }

            InternetaakService = StrictFake.Create<IInternetaakService>([.. internetaakImplementations]);

            ActorService = StrictFake.Create<IActorService>(taken == null
                ? []
                : [(nameof(IActorService.GetActorAsync), a => Task.FromResult(actoren[(string)a[0]!]))]);

            KlantcontactService = StrictFake.Create<IKlantcontactService>(klantcontact == null
                ? []
                : [(nameof(IKlantcontactService.GetKlantcontactAsync), _ => Task.FromResult(klantcontact))]);

            Service = new ContactverzoekAutorisatieGuardService(
                ObjectApi, InternetaakService, ActorService, KlantcontactService,
                NullLogger<ContactverzoekAutorisatieGuardService>.Instance);
        }

        public int Lookups =>
            StrictFake.CallsOf(ObjectApi).Calls.Count + StrictFake.CallsOf(InternetaakService).Calls.Count +
            StrictFake.CallsOf(ActorService).Calls.Count + StrictFake.CallsOf(KlantcontactService).Calls.Count;
    }

    // ---- functioneel beheerder ---------------------------------------

    [TestMethod]
    public async Task Beheerder_IsAllowed_OnEveryGuard_WithoutAnyLookup()
    {
        var fixture = new Fixture();
        var user = User(beheerder: true);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.NewGuid(), user);
        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Taak(), user);
        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(Guid.NewGuid(), user);
        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync("123", user);
        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync("456", user);
        await fixture.Service.GuardAgainstGeenToegangTotAfdelingOfGroepAsync("Anything", user);

        Assert.AreEqual(0, fixture.Lookups, "a beheerder must not trigger any upstream lookup");
    }

    // ---- by interne taak id ------------------------------------------

    [TestMethod]
    public async Task Member_OfTheAfdelingOfTheTaak_IsAllowed()
    {
        var taak = Taak(AfdelingActor(Afdeling));
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), taken: [taak]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User());
    }

    [TestMethod]
    public async Task Member_OfTheGroepOfTheTaak_IsAllowed()
    {
        var taak = Taak(GroepActor("Team A"));
        var fixture = new Fixture(Registered(groepen: ["Team A"]), taken: [taak]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User());
    }

    [TestMethod]
    public async Task Member_OfOneOfSeveralAssignedAfdelingenAndGroepen_IsAllowed()
    {
        var taak = Taak(AfdelingActor(OtherAfdeling), GroepActor("Team A"), MedewerkerActor("Someone"));
        var fixture = new Fixture(Registered(groepen: ["Team A"]), taken: [taak]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User());
    }

    [TestMethod]
    public async Task NonMember_IsDenied()
    {
        var taak = Taak(AfdelingActor(Afdeling));
        var fixture = new Fixture(Registered(afdelingen: [OtherAfdeling]), taken: [taak]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    [TestMethod]
    public async Task NamesAreComparedIgnoringCaseAndWhitespace()
    {
        var taak = Taak(AfdelingActor("  burgerZAKEN "));
        var fixture = new Fixture(Registered(afdelingen: ["Burgerzaken"]), taken: [taak]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User());
    }

    [TestMethod]
    public async Task Taak_AssignedOnlyToAMedewerker_IsDenied_EvenWhenTheNameMatches()
    {
        // assigning only to a medewerker must not make the taak visible to everybody
        var taak = Taak(MedewerkerActor(Afdeling));
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), taken: [taak]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    [TestMethod]
    public async Task Taak_WithoutActors_IsDenied_WithoutLookingUpTheUser()
    {
        var taak = Taak();
        var fixture = new Fixture(medewerkers: null, taken: [taak]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    [TestMethod]
    public async Task Actor_OfAnUnknownType_DoesNotGiveAccess()
    {
        var taak = Taak(NewActor(Afdeling, "xyz"));
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), taken: [taak]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    [TestMethod]
    public async Task User_NotRegisteredInTheObjectregister_IsDenied()
    {
        var taak = Taak(AfdelingActor(Afdeling));
        var fixture = new Fixture(medewerkers: [], taken: [taak]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    [TestMethod]
    public async Task User_RegisteredTwiceInTheObjectregister_ThrowsAConflict()
    {
        var taak = Taak(AfdelingActor(Afdeling));
        var fixture = new Fixture([.. Registered(afdelingen: [Afdeling]), .. Registered(afdelingen: [Afdeling])], taken: [taak]);

        await Assert.ThrowsExceptionAsync<ConflictException>(
            () => fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid.Parse(taak.Uuid), User()));
    }

    // ---- with an already loaded interne taak ---------------------------------------------------------------------

    [TestMethod]
    public async Task LoadedInternetaak_IsChecked_WithoutFetchingItsActorsAgain()
    {
        var taak = Taak(AfdelingActor(Afdeling));
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]));

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(taak, User());

        Assert.AreEqual(0, StrictFake.CallsOf(fixture.InternetaakService).Calls.Count);
        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ActorService).Calls.Count);
    }

    [TestMethod]
    public async Task LoadedInternetaak_OfAnotherAfdeling_IsDenied()
    {
        var fixture = new Fixture(Registered(afdelingen: [OtherAfdeling]));

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepAsync(Taak(AfdelingActor(Afdeling)), User()));
    }

    // ---- by klantcontact -----------------------------------------------------------------------------------------

    private static Klantcontact KlantcontactMet(params Internetaak[] taken) => new()
    {
        Uuid = Guid.NewGuid(),
        Url = "http://openklant/klantcontacten/x",
        LeiddeTotInterneTaken = [.. taken]
    };

    [TestMethod]
    public async Task Klantcontact_IsAllowed_WhenTheUserHasAccessToAtLeastOneOfItsTaken()
    {
        var foreign = Taak(AfdelingActor(OtherAfdeling));
        var own = Taak(AfdelingActor(Afdeling));
        var klantcontact = KlantcontactMet(foreign, own);
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), taken: [foreign, own], klantcontact: klantcontact);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(klantcontact.Uuid, User());
    }

    [TestMethod]
    public async Task Klantcontact_IsDenied_WhenAllItsTakenAreForeign()
    {
        var foreign = Taak(AfdelingActor(OtherAfdeling));
        var klantcontact = KlantcontactMet(foreign);
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), taken: [foreign], klantcontact: klantcontact);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(klantcontact.Uuid, User()));
    }

    [TestMethod]
    public async Task Klantcontact_WithoutTaken_IsDenied()
    {
        var klantcontact = KlantcontactMet();
        var fixture = new Fixture(klantcontact: klantcontact);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(klantcontact.Uuid, User()));
    }

    // ---- by internetaak nummer / klantcontact nummer -----------------

    [TestMethod]
    public async Task InternetaakNummer_OfAMemberTaak_IsAllowed_AndQueriedByNummer()
    {
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), queryResult: [Taak(AfdelingActor(Afdeling))]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync("123", User());

        Assert.AreEqual(1, fixture.Queries.Count);
        Assert.AreEqual("123", fixture.Queries[0].Nummer);
        Assert.IsNull(fixture.Queries[0].Klantcontact__Nummer);
        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ActorService).Calls.Count, "the query result already has its actors");
    }

    [TestMethod]
    public async Task InternetaakNummer_OfAForeignTaak_IsDenied()
    {
        var fixture = new Fixture(Registered(afdelingen: [OtherAfdeling]), queryResult: [Taak(AfdelingActor(Afdeling))]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync("123", User()));
    }

    [TestMethod]
    public async Task InternetaakNummer_WithoutMatch_Passes_SoTheCallerCanReportNotFound()
    {
        var fixture = new Fixture(queryResult: []);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync("123", User());

        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ObjectApi).Calls.Count);
    }

    [TestMethod]
    public async Task InternetaakNummer_WithSeveralMatches_Passes_SoTheCallerCanReportTheAmbiguity()
    {
        var fixture = new Fixture(queryResult: [Taak(AfdelingActor(Afdeling)), Taak(AfdelingActor(OtherAfdeling))]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync("123", User());

        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ObjectApi).Calls.Count);
    }

    [TestMethod]
    public async Task KlantcontactNummer_OfAMemberTaak_IsAllowed_AndQueriedByKlantcontactNummer()
    {
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]), queryResult: [Taak(AfdelingActor(Afdeling))]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync("KC-1", User());

        Assert.AreEqual(1, fixture.Queries.Count);
        Assert.AreEqual("KC-1", fixture.Queries[0].Klantcontact__Nummer);
        Assert.IsNull(fixture.Queries[0].Nummer);
    }

    [TestMethod]
    public async Task KlantcontactNummer_OfAForeignTaak_IsDenied()
    {
        var fixture = new Fixture(Registered(afdelingen: [OtherAfdeling]), queryResult: [Taak(AfdelingActor(Afdeling))]);

        await AssertDenied(fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync("KC-1", User()));
    }

    [TestMethod]
    public async Task KlantcontactNummer_WithoutMatch_Passes_SoTheCallerCanReportNotFound()
    {
        var fixture = new Fixture(queryResult: []);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync("KC-1", User());

        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ObjectApi).Calls.Count);
    }

    [TestMethod]
    public async Task KlantcontactNummer_WithSeveralMatches_Passes_SoTheCallerCanReportTheAmbiguity()
    {
        var fixture = new Fixture(queryResult: [Taak(AfdelingActor(Afdeling)), Taak(AfdelingActor(OtherAfdeling))]);

        await fixture.Service.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync("KC-1", User());

        Assert.AreEqual(0, StrictFake.CallsOf(fixture.ObjectApi).Calls.Count);
    }

    // ---- by afdeling/groep name (worklist) ---------------------------

    [TestMethod]
    public async Task Worklist_OfOwnAfdeling_IsAllowed()
    {
        var fixture = new Fixture(Registered(afdelingen: [Afdeling]));

        await fixture.Service.GuardAgainstGeenToegangTotAfdelingOfGroepAsync(Afdeling, User());
    }

    [TestMethod]
    public async Task Worklist_OfOwnGroep_IsAllowed()
    {
        var fixture = new Fixture(Registered(groepen: ["Team A"]));

        await fixture.Service.GuardAgainstGeenToegangTotAfdelingOfGroepAsync("team a", User());
    }

    [TestMethod]
    public async Task Worklist_OfAnotherAfdeling_IsDenied_WithTheAfdelingMessage()
    {
        var fixture = new Fixture(Registered(afdelingen: [OtherAfdeling]));

        await AssertDenied(fixture.Service.GuardAgainstGeenToegangTotAfdelingOfGroepAsync(Afdeling, User()), NoAccessAfdelingMessage);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public async Task Worklist_WithoutAName_IsDenied_WithoutLookingUpTheUser(string? name)
    {
        var fixture = new Fixture();

        await AssertDenied(fixture.Service.GuardAgainstGeenToegangTotAfdelingOfGroepAsync(name!, User()), NoAccessAfdelingMessage);
        Assert.AreEqual(0, fixture.Lookups);
    }
}
