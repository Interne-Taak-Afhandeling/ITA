using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using InterneTaakAfhandeling.Web.Server.Services.LogboekService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InterneTaakAfhandeling.Web.Server.Features.KlantContact.CreateKlantContact;

[Route("api/klantcontacten")]
[ApiController]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class CreateKlantContactController : Controller
{
    private readonly ICreateKlantContactService _createKlantContactService;
    private readonly ILogboekService _logboekService;
    private readonly ILogger<CreateKlantContactController> _logger;
    private readonly ITAUser _user;


    private readonly IInternetaakGuardService _internetaakGuardService;
    private readonly IContactverzoekAutorisatieGuardService _contactverzoekAutorisatieGuardService;

    public CreateKlantContactController(
        ITAUser user,
        ICreateKlantContactService createKlantContactService,
        ILogger<CreateKlantContactController> logger,
        ILogboekService logboekService,
        IInternetaakGuardService internetaakGuardService,
        IContactverzoekAutorisatieGuardService contactverzoekAutorisatieGuardService)
    {
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _createKlantContactService = createKlantContactService ??
                                     throw new ArgumentNullException(nameof(createKlantContactService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _logboekService = logboekService ?? throw new ArgumentNullException(nameof(logboekService));
        _internetaakGuardService = internetaakGuardService ?? throw new ArgumentNullException(nameof(internetaakGuardService));
        _contactverzoekAutorisatieGuardService = contactverzoekAutorisatieGuardService ?? throw new ArgumentNullException(nameof(contactverzoekAutorisatieGuardService));
    }

    [ProducesResponseType(typeof(RelatedKlantcontactResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ITAException), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [HttpPost("add-klantcontact")] //todo refactor, route should be api/klantcontacten/[klantcontactUuid]/klantcontacten
    public async Task<IActionResult> CreateRelatedKlantcontact([FromBody] CreateRelatedKlantcontactRequestModel request)
    {
        await _contactverzoekAutorisatieGuardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(request.InterneTaakId, _user);
        await _internetaakGuardService.GuardAgainstVerwerktAsync(request.InterneTaakId);
        await _internetaakGuardService.GuardAgainstKlantcontactNietGerelateerdAsync(request.InterneTaakId, request.AanleidinggevendKlantcontactUuid);

        try
        {
            _logger.LogInformation(
                "Creating related klantcontact with aanleidinggevendKlantcontact UUID: {aanleidinggevendKlantcontactUuid}",
                request.AanleidinggevendKlantcontactUuid);

            var result = await _createKlantContactService.CreateRelatedKlantcontactAsync(
                request.KlantcontactRequest,
                request.AanleidinggevendKlantcontactUuid,
                request.InterneTaakId,
                _user.Email,
                _user.Name,
                request.PartijUuid
            );

            // logging klantcontact
            await _logboekService.LogContactRequestAction(KnownContactAction.Klantcontact(result, _user,request.InterneNotitie), request.InterneTaakId);

            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ConflictException ex)
        {
            _logger.LogError(ex, "Conflict error creating related klantcontact {aanleidinggevendKlantcontactUuid}",
                request.AanleidinggevendKlantcontactUuid);
            return StatusCode(409, new ITAException
            {
                Message = ex.Message,
                Code = ex.Code
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error creating related klantcontact {aanleidinggevendKlantcontactUuid}",
                request.AanleidinggevendKlantcontactUuid);
            return StatusCode(409, new ITAException
            {
                Message = ex.Message,
                Code = "UNEXPECTED_ERROR"
            });
        }
    }
}
