using InterneTaakAfhandeling.Common.ApiClients;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using Microsoft.Extensions.Logging.Abstractions;

namespace InterneTaakAfhandeling.UnitTest.Guards;

// Direct assignment to a medewerker (without afdeling/groep) must grant access to that medewerker only.
// These cases never reach the object-register / actor lookups, so those dependencies are not needed.
[TestClass]
public class ContactverzoekAutorisatieGuardServiceDirecteToewijzingTests
{
    private static readonly ITAUser User = new()
    {
        Email = "johndoe@test.nl",
        ObjectregisterMedewerkerId = "obj-123",
        Name = "john"
    };

    private static ContactverzoekAutorisatieGuardService CreateSut() =>
        new(null!, null!, null!, null!, NullLogger<ContactverzoekAutorisatieGuardService>.Instance);

    private static Actor Medewerker(KnownMedewerkerIdentificators kind, string objectId, bool actief = true) => new()
    {
        Uuid = Guid.NewGuid().ToString(),
        SoortActor = SoortActor.medewerker,
        IndicatieActief = actief,
        Actoridentificator = new Actoridentificator
        {
            ObjectId = objectId,
            CodeObjecttype = kind.CodeObjecttype,
            CodeRegister = kind.CodeRegister,
            CodeSoortObjectId = kind.CodeSoortObjectId
        }
    };

    private static Internetaak TaakMet(params Actor[] actoren) =>
        new() { Uuid = Guid.NewGuid().ToString(), Url = "http://x", ToegewezenAanActoren = [.. actoren] };

    [TestMethod]
    public async Task DirectToegewezenViaEntraEmail_HeeftToegang() =>
        await CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
            TaakMet(Medewerker(KnownMedewerkerIdentificators.EmailFromEntraId, User.Email.ToUpperInvariant())), User);

    [TestMethod]
    public async Task DirectToegewezenViaHandmatigEmail_HeeftToegang() =>
        await CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
            TaakMet(Medewerker(KnownMedewerkerIdentificators.EmailHandmatig, User.Email)), User);

    [TestMethod]
    public async Task DirectToegewezenViaObjectregisterId_HeeftToegang() =>
        await CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
            TaakMet(Medewerker(KnownMedewerkerIdentificators.ObjectRegisterId, "obj-123")), User);

    [TestMethod]
    public async Task DirectToegewezenAanAndereMedewerkerZonderAfdelingOfGroep_GeenToegang() =>
        await Assert.ThrowsExceptionAsync<GeenToegangException>(() =>
            CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
                TaakMet(Medewerker(KnownMedewerkerIdentificators.EmailFromEntraId, "piet@gemeente.nl")), User));

    [TestMethod]
    public async Task EmailKomtOvereenMaarRegisterNiet_GeenToegang() =>
        await Assert.ThrowsExceptionAsync<GeenToegangException>(() =>
            CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
                TaakMet(Medewerker(KnownMedewerkerIdentificators.ObjectRegisterId, User.Email)), User));

    [TestMethod]
    public async Task InactieveActorVanGebruiker_GeenToegang() =>
        await Assert.ThrowsExceptionAsync<GeenToegangException>(() =>
            CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(
                TaakMet(Medewerker(KnownMedewerkerIdentificators.EmailFromEntraId, User.Email, actief: false)), User));

    [TestMethod]
    public async Task GeenActoren_GeenToegang() =>
        await Assert.ThrowsExceptionAsync<GeenToegangException>(() =>
            CreateSut().GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(TaakMet(), User));
}
