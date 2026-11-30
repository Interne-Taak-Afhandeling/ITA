using InterneTaakAfhandeling.Web.Server.Authentication;
using InterneTaakAfhandeling.Web.Server.Guards;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InterneTaakAfhandeling.Web.Server.Features.InternetakenOverviews.MyInternetakenOverview
{
    [Route("api/internetaken")]
    [ApiController]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public class MyInterneTakenOverviewController(IMyInterneTakenOverviewService myInterneTakenOverviewService, ITAUser user) : Controller
    {
        private readonly IMyInterneTakenOverviewService _myInterneTakenOverviewService = myInterneTakenOverviewService ?? throw new ArgumentNullException(nameof(myInterneTakenOverviewService));


        [ProducesResponseType(typeof(List<MyInterneTaakOverviewItem>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ContactverzoekAccessNotRequired("Result is scoped to the logged-in user")]
        [HttpGet("aan-mij-toegewezen")]
        public async Task<IActionResult> GetInternetaken([FromQuery] bool afgerond)
        {
            var result = await _myInterneTakenOverviewService.GetInterneTakenByAssignedUser(user, afgerond);
            return Ok(result);
        }

    }
}
