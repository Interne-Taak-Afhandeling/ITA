using System.ComponentModel.DataAnnotations;
using InterneTaakAfhandeling.Web.Server.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InterneTaakAfhandeling.Web.Server.Features.InternetakenOverviews.AllInternetakenOverview;

[Route("api/medewerker-actoren")]
[ApiController]
[Authorize(Policy = ITAPolicy.Name)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class MedewerkerActorenController(IMedewerkerActorenService medewerkerActorenService) : Controller
{
    private const int MinSearchLength = 2;

    /// <summary>
    /// Search medewerkers as known in OpenKlant (actoren), for the medewerker filter of the werklijsten.
    /// GET /api/medewerker-actoren?search=abc
    /// </summary>
    [ProducesResponseType(typeof(IReadOnlyList<MedewerkerActorGroep>), StatusCodes.Status200OK)]
    [HttpGet]
    public async Task<IActionResult> Search([FromQuery, MaxLength(200)] string? search)
    {
        if (string.IsNullOrWhiteSpace(search) || search.Trim().Length < MinSearchLength)
        {
            return Ok(Array.Empty<MedewerkerActorGroep>());
        }

        return Ok(await medewerkerActorenService.SearchAsync(search));
    }
}
