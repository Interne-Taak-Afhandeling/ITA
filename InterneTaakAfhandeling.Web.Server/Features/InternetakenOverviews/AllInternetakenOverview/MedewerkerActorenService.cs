using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Common.Services.Actors;

namespace InterneTaakAfhandeling.Web.Server.Features.InternetakenOverviews.AllInternetakenOverview;

/// <summary>
/// A medewerker as known in OpenKlant. One person can have several actors (objectregister id, Entra e-mail,
/// manually entered e-mail, duplicates); actors with the same name are grouped into one medewerker.
/// </summary>
public record MedewerkerActorGroep(string Naam, IReadOnlyList<Guid> ActorUuids);

public interface IMedewerkerActorenService
{
    /// <summary>
    /// Searches the medewerker actors in OpenKlant by (part of) the name and groups actors that have the same name.
    /// </summary>
    Task<IReadOnlyList<MedewerkerActorGroep>> SearchAsync(string search);
}

public class MedewerkerActorenService(IActorService actorService) : IMedewerkerActorenService
{
    private const int MaxActors = 100;

    public async Task<IReadOnlyList<MedewerkerActorGroep>> SearchAsync(string search)
    {
        // IndicatieActief is deliberately not filtered: afgehandelde contactverzoeken can be assigned to actors that are no longer active.
        var actors = await actorService.SearchActorsByNaamAsync(search.Trim(), SoortActor.medewerker, MaxActors);

        return actors
            .Where(actor => !string.IsNullOrWhiteSpace(actor.Naam) && Guid.TryParse(actor.Uuid, out _))
            .GroupBy(actor => Normalize(actor.Naam!), StringComparer.OrdinalIgnoreCase)
            .Select(group => new MedewerkerActorGroep(
                group.First().Naam!.Trim(),
                group.Select(actor => Guid.Parse(actor.Uuid)).Distinct().ToList()))
            .OrderBy(group => group.Naam, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string Normalize(string naam) => string.Join(' ', naam.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
