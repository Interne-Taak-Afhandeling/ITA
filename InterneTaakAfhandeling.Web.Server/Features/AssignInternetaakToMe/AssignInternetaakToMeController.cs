using InterneTaakAfhandeling.Common.Helpers;
using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using InterneTaakAfhandeling.Web.Server.Services.LogboekService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InterneTaakAfhandeling.Web.Server.Features.AssignInternetaakToMe
{
    [Route("api/internetaken")]
    [ApiController]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public class AssignInternetaakToMeController(
        IAssignInternetaakToMeService AssignInternetakenService,
        ITAUser user,
        ILogboekService logboekService,
        IInternetaakGuardService internetaakGuardService,
        IContactverzoekAutorisatieGuardService contactverzoekAutorisatieGuardService,
        ILogger<AssignInternetaakToMeController> logger) : Controller
    {
        private readonly IAssignInternetaakToMeService _AssignInternetakenService = AssignInternetakenService;
        private readonly ITAUser _user = user;
        private readonly ILogboekService _logboekService = logboekService ?? throw new ArgumentNullException(nameof(logboekService));
        private readonly IInternetaakGuardService _internetaakGuardService = internetaakGuardService ?? throw new ArgumentNullException(nameof(internetaakGuardService));
        private readonly ILogger<AssignInternetaakToMeController> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
        [HttpPost("{internetaakId}/aan-mij-toewijzen")]
        public async Task<IActionResult> AssignInternetakenAsync([FromRoute] Guid internetaakId)
        {
            await contactverzoekAutorisatieGuardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakAsync(internetaakId, _user);
            await _internetaakGuardService.GuardAgainstVerwerktAsync(internetaakId);

            try
            {
                var (updatedInterneTaak, currentUserActor) = await _AssignInternetakenService.ToSelfAsync(internetaakId, user);

                var assignedAction = KnownContactAction.AssignedToSelf(currentUserActor.Uuid, _user);
                await _logboekService.LogContactRequestAction(assignedAction, internetaakId);

                return Ok(updatedInterneTaak);
            }
            catch (Exception ex)
            {
                var safeUserEmail = SecureLogging.SanitizeAndTruncate(user.Email, 5);

                _logger.LogError(ex, "Error assigning internetaak {InternetaakId} to user {SafeUserEmail}",
          internetaakId, safeUserEmail);
                throw;
            }
        }
    }
}
