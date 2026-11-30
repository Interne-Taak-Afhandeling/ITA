using InterneTaakAfhandeling.Common.Exceptions;
using InterneTaakAfhandeling.Web.Server.Authentication;
using Microsoft.AspNetCore.Mvc.Filters;

namespace InterneTaakAfhandeling.Web.Server.Guards;

// Authorizes every action marked with `ContactverzoekAccessAttribute` before the
// action body runs (so before any try/catch in the action, and before the status/relation guards).
// Runs after model binding, so ids from the request body are available.
// When the attribute is present but no id can be resolved, access is denied.
public class ContactverzoekAccessFilter(
    IContactverzoekAutorisatieGuardService guardService,
    ITAUser user) : IAsyncActionFilter
{
    private static readonly string[] InternetaakRouteKeys = ["internetaakId", "id"];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var attribute = context.ActionDescriptor.EndpointMetadata
            .OfType<ContactverzoekAccessAttribute>()
            .LastOrDefault();

        if (attribute != null)
        {
            await AuthorizeAsync(attribute.Target, context);
        }

        await next();
    }

    private async Task AuthorizeAsync(AccessTarget target, ActionExecutingContext context)
    {
        switch (target)
        {
            case AccessTarget.Internetaak when TryGetInternetaakId(context, out var internetaakId):
                await guardService.GuardAgainstGeenLidVanAfdelingOfGroepAsync(internetaakId, user);
                return;

            case AccessTarget.Klantcontact
                when context.RouteData.Values.TryGetValue("klantcontactId", out var raw) &&
                     Guid.TryParse(raw?.ToString(), out var klantcontactId):
                await guardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(klantcontactId, user);
                return;

            case AccessTarget.InternetaakNummer when TryGetRouteString(context, "internetaakNummer", out var internetaakNummer):
                await guardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync(internetaakNummer, user);
                return;

            case AccessTarget.KlantcontactNummer when TryGetRouteString(context, "nummer", out var klantcontactNummer):
                await guardService.GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync(klantcontactNummer, user);
                return;

            case AccessTarget.AfdelingOfGroep:
                var request = context.ActionArguments.Values.OfType<IAfdelingOfGroepRequest>().FirstOrDefault();
                if (request != null)
                {
                    await guardService.GuardAgainstGeenToegangTotAfdelingOfGroepAsync(request.NaamActor ?? string.Empty, user);
                    return;
                }

                break;
        }

        throw new GeenToegangException("Je hebt geen toegang tot dit contactverzoek.");
    }

    private static bool TryGetRouteString(ActionExecutingContext context, string key, out string value)
    {
        value = context.RouteData.Values.TryGetValue(key, out var raw) ? raw?.ToString() ?? string.Empty : string.Empty;
        return !string.IsNullOrWhiteSpace(value);
    }

    private static bool TryGetInternetaakId(ActionExecutingContext context, out Guid internetaakId)
    {
        foreach (var key in InternetaakRouteKeys)
        {
            if (context.RouteData.Values.TryGetValue(key, out var raw) && Guid.TryParse(raw?.ToString(), out internetaakId))
            {
                return true;
            }
        }

        var request = context.ActionArguments.Values.OfType<IContactverzoekRequest>().FirstOrDefault();
        internetaakId = request?.InterneTaakId ?? Guid.Empty;
        return request != null;
    }
}
