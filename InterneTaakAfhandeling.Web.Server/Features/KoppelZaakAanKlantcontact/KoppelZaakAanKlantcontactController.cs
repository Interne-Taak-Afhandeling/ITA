using InterneTaakAfhandeling.Common.Services.Klantcontacten;
using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Common.Helpers;
using InterneTaakAfhandeling.Common.ApiClients;
using InterneTaakAfhandeling.Common.Services.Actors;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.ApiClients.ZakenApi;
using InterneTaakAfhandeling.Common.ApiClients.ZakenApi.Models;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using InterneTaakAfhandeling.Web.Server.Services.LogboekService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InterneTaakAfhandeling.Web.Server.Features.KoppelZaak;

[Route("api/internetaken")]
[ApiController]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class KoppelZaakAanKlantcontactController : Controller
{
    private readonly ILogboekService _logboekService;
    private readonly ILogger<KoppelZaakAanKlantcontactController> _logger;
    private readonly IOpenKlantApiClient _openKlantApiClient;
    private readonly IZakenApiClient _zakenApiClient;
    private readonly ITAUser _user;
    private readonly IInternetaakGuardService _internetaakGuardService;
    private readonly IContactverzoekAutorisatieGuardService _contactverzoekAutorisatieGuardService;
    private readonly IActorService _actorService;
    private readonly IKlantcontactService _klantcontactService;

    public KoppelZaakAanKlantcontactController(
        IZakenApiClient zakenApiClient,
        IOpenKlantApiClient openKlantApiClient,
        ILogger<KoppelZaakAanKlantcontactController> logger,
        ILogboekService logboekService,
        IInternetaakGuardService internetaakGuardService,
        IContactverzoekAutorisatieGuardService contactverzoekAutorisatieGuardService,
        ITAUser user,
        IActorService actorService,
        IKlantcontactService klantcontactService)
    {
        _zakenApiClient = zakenApiClient ?? throw new ArgumentNullException(nameof(zakenApiClient));
        _openKlantApiClient = openKlantApiClient ?? throw new ArgumentNullException(nameof(openKlantApiClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _logboekService = logboekService ?? throw new ArgumentNullException(nameof(logboekService));
        _internetaakGuardService = internetaakGuardService ?? throw new ArgumentNullException(nameof(internetaakGuardService));
        _user = user;
        _contactverzoekAutorisatieGuardService = contactverzoekAutorisatieGuardService ?? throw new ArgumentNullException(nameof(contactverzoekAutorisatieGuardService));
        _actorService = actorService ?? throw new ArgumentNullException(nameof(actorService));
        _klantcontactService = klantcontactService ?? throw new ArgumentNullException(nameof(klantcontactService));
    }

    [HttpPost("koppel-zaak")]
    [ProducesResponseType(typeof(KoppelZaakAanKlantcontactResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> KoppelZaakAanKlantcontact([FromBody] KoppelZaakAanKlantcontactRequest request)
    {
        if (!Guid.TryParse(request.InternetaakId, out var internetaakGuid))
            return BadRequest(new ProblemDetails
            {
                Title = "Ongeldige aanvraag",
                Detail = "InternetaakId is geen geldig UUID",
                Status = StatusCodes.Status400BadRequest
            });

        await _contactverzoekAutorisatieGuardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(internetaakGuid, _user);
        await _internetaakGuardService.GuardAgainstVerwerktAsync(internetaakGuid);

        try
        {
            if (string.IsNullOrWhiteSpace(request.ZaakIdentificatie))
                return BadRequest(new ProblemDetails
                {
                    Title = "Ongeldige aanvraag",
                    Detail = "Zaaknummer (identificatie) is vereist",
                    Status = StatusCodes.Status400BadRequest
                });

            if (request.AanleidinggevendKlantcontactUuid == default)
                return BadRequest(new ProblemDetails
                {
                    Title = "Ongeldige aanvraag",
                    Detail = "Aanleidinggevend klantcontact UUID is vereist",
                    Status = StatusCodes.Status400BadRequest
                });

            var safeZaakId = SecureLogging.SanitizeAndTruncate(request.ZaakIdentificatie, 50);

            _logger.LogInformation("Zoeken naar zaak met identificatie: {SafeZaakId}", safeZaakId);
            var zaak = await _zakenApiClient.GetZaakByIdentificatieAsync(request.ZaakIdentificatie);

            if (zaak == null)
                return NotFound(new ProblemDetails
                {
                    Title = "Zaak niet gevonden",
                    Detail = $"Geen zaak gevonden met identificatie: {safeZaakId}",
                    Status = StatusCodes.Status404NotFound
                });

            _logger.LogInformation("Ophalen aanleidinggevend klantcontact met UUID: {SafeKlantcontactUuid}",
                request.AanleidinggevendKlantcontactUuid);
            var aanleidinggevendKlantcontact =
                await _klantcontactService.GetKlantcontactAsync(request.AanleidinggevendKlantcontactUuid);

            if (aanleidinggevendKlantcontact == null)
                return NotFound(new ProblemDetails
                {
                    Title = "Aanleidinggevend klantcontact niet gevonden",
                    Detail = $"Geen klantcontact gevonden met UUID: {request.AanleidinggevendKlantcontactUuid}",
                    Status = StatusCodes.Status404NotFound
                });
            // validating internetaak is related to klant contact 
            var isInternetaakRelatedToKlantContact = aanleidinggevendKlantcontact?.LeiddeTotInterneTaken?
                .Where(x => x.Uuid == request.InternetaakId).Any();
            if (isInternetaakRelatedToKlantContact != true)
                return NotFound(new ProblemDetails
                {
                    Title = "Internetaak niet gerelateerd aan klantcontact",
                    Detail = $"Internetaak is niet gekoppeld aan klantcontact met UUID: {request.AanleidinggevendKlantcontactUuid}",
                    Status = StatusCodes.Status409Conflict
                });


            var onderwerpobject =
                await KoppelZaakAanOnderwerpobject(aanleidinggevendKlantcontact, zaak.Uuid, request.InternetaakId);

            return Ok(new KoppelZaakAanKlantcontactResult
            {
                Zaak = zaak,
                Klantcontact = aanleidinggevendKlantcontact,
                Onderwerpobject = onderwerpobject
            });
        }
        catch (Exception ex)
        {
            var safeZaakId = SecureLogging.SanitizeAndTruncate(request.ZaakIdentificatie, 50);

            _logger.LogError(ex,
                "Fout bij koppelen van zaak {SafeZaakId} aan aanleidinggevend klantcontact {SafeKlantcontactUuid}",
                safeZaakId, request.AanleidinggevendKlantcontactUuid);

            throw new ConflictException(
                $"Er is een fout opgetreden bij het koppelen van de zaak: {ex.Message}",
                "ZAAK_KOPPELEN_GEFAALD");
        }
    }



    private async Task<Onderwerpobject?> GetOnderwerpobjectAsync(Guid uuid)
    {
        var response = await _openKlantApiClient.GetAsyncHttpResponse($"onderwerpobjecten/{uuid}");

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Onderwerpobject>();
    }



    private async Task<Onderwerpobject> KoppelZaakAanOnderwerpobject(Klantcontact klantcontact, string zaakUuid,
        string internetaakId)
    {
        _logger.LogInformation("Koppelen zaak aan klantcontact met UUID: {SafeKlantcontactUuid}", klantcontact.Uuid);

        Onderwerpobject? bestaandZaakOnderwerpobject = null;
        var zaakOnderwerpobjectCount = 0;

        if (klantcontact.GingOverOnderwerpobjecten?.Count > 0)
            foreach (var onderwerpobjectRef in klantcontact.GingOverOnderwerpobjecten)
            {
                if (onderwerpobjectRef?.Uuid == null) continue;

                var onderwerpobject = await GetOnderwerpobjectAsync(onderwerpobjectRef.Uuid.Value);

                if (onderwerpobject?.Onderwerpobjectidentificator != null &&
                    onderwerpobject.Onderwerpobjectidentificator.CodeObjecttype == "zgw-Zaak" &&
                    onderwerpobject.Onderwerpobjectidentificator.CodeRegister == "openzaak")
                {
                    _logger.LogInformation("Zaak-onderwerpobject gevonden: {SafeOnderwerpUuid}", onderwerpobject.Uuid);
                    zaakOnderwerpobjectCount++;

                    bestaandZaakOnderwerpobject ??= onderwerpobject;
                }
            }

        // Check of er meerdere zaak-gerelateerde onderwerpobjecten zijn
        if (zaakOnderwerpobjectCount > 1)
        {
            _logger.LogWarning(
                "Klantcontact {SafeKlantcontactUuid} heeft {ZaakOnderwerpobjectCount} zaak-gerelateerde onderwerpobjecten. Het koppelen van een nieuwe zaak wordt niet ondersteund in deze situatie.",
                klantcontact.Uuid, zaakOnderwerpobjectCount);
            throw new ConflictException(
                "Het koppelen van een nieuwe zaak wordt niet ondersteund omdat er al meerdere zaken gekoppeld zijn aan dit contactverzoek.",
                "MEERDERE_ZAKEN_GEKOPPELD");
        }

        var request = new KlantcontactOnderwerpobjectRequest
        {
            Klantcontact = new KlantcontactReference { Uuid = klantcontact.Uuid },
            WasKlantcontact = null, // opzettelijk null voor zaak-koppeling
            Onderwerpobjectidentificator = new Onderwerpobjectidentificator
            {
                ObjectId = zaakUuid,
                CodeObjecttype = "zgw-Zaak",
                CodeRegister = "openzaak",
                CodeSoortObjectId = "uuid"
            }
        };
        
        if (bestaandZaakOnderwerpobject?.Uuid != null)
        {
            var safeZaakUuid = SecureLogging.SanitizeAndTruncate(zaakUuid, 50);
            _logger.LogInformation(
                "Bijwerken bestaand zaak-onderwerpobject {SafeOnderwerpUuid} met nieuwe zaak {SafeZaakUuid}",
                bestaandZaakOnderwerpobject.Uuid, safeZaakUuid);

            var modifiedKlantContact = await _openKlantApiClient.UpdateOnderwerpobjectAsync(bestaandZaakOnderwerpobject.Uuid.Value, request);
            await _logboekService.LogContactRequestAction(KnownContactAction.CaseModified(zaakUuid, _user),
                Guid.Parse(internetaakId));
            return modifiedKlantContact;
        }
        else
        {
            var safeZaakUuid = SecureLogging.SanitizeAndTruncate(zaakUuid, 50);
            _logger.LogInformation(
                "Aanmaken nieuw onderwerpobject voor zaak {SafeZaakUuid} en klantcontact {SafeKlantUuid}",
                safeZaakUuid, klantcontact.Uuid);

            var linkedKlantContact = await _openKlantApiClient.CreateOnderwerpobjectAsync(request);

            await _logboekService.LogContactRequestAction(KnownContactAction.CaseLinked(zaakUuid, _user),
                Guid.Parse(internetaakId));

            return linkedKlantContact;
        }
    }


   
    private async Task<Actor?> GetEntraActorByEmailAsync(string userEmail)
    {

        if (!string.IsNullOrWhiteSpace(userEmail))
        {
            var fromEntra = await _actorService.QueryActorAsync(new ActorQuery
            {
                ActoridentificatorCodeObjecttype = KnownMedewerkerIdentificators.EmailFromEntraId.CodeObjecttype,
                ActoridentificatorCodeRegister = KnownMedewerkerIdentificators.EmailFromEntraId.CodeRegister,
                ActoridentificatorCodeSoortObjectId = KnownMedewerkerIdentificators.EmailFromEntraId.CodeSoortObjectId,
                IndicatieActief = true,
                SoortActor = SoortActor.medewerker,
                ActoridentificatorObjectId = userEmail
            });

            return fromEntra;

        }

        return null;
    }

}

public class KoppelZaakAanKlantcontactRequest
{
    public required string ZaakIdentificatie { get; set; }
    public required Guid AanleidinggevendKlantcontactUuid { get; set; }

    public required string InternetaakId { get; set; }
}

public class KoppelZaakAanKlantcontactResult
{
    public required Zaak Zaak { get; set; }
    public required Klantcontact Klantcontact { get; set; }
    public required Onderwerpobject Onderwerpobject { get; set; }
}
