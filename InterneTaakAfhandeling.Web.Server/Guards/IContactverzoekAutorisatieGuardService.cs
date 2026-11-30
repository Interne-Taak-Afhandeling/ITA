using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;
using InterneTaakAfhandeling.Web.Server.Authentication;

namespace InterneTaakAfhandeling.Web.Server.Guards;

public interface IContactverzoekAutorisatieGuardService
{
    /// <summary>
    /// Throws <see cref="InterneTaakAfhandeling.Common.Exceptions.GeenToegangException"/> if the user is not
    /// a functioneel beheerder and does not belong to the afdeling/groep the interne taak is assigned to.
    /// </summary>
    Task GuardAgainstGeenLidVanAfdelingOfGroepAsync(Internetaak internetaak, ITAUser user);

    /// <summary>
    /// Same rule as the overload above, for callers that only have the id of the interne taak.
    /// Loads the interne taak and its assigned actors (skipped for a functioneel beheerder).
    /// </summary>
    Task GuardAgainstGeenLidVanAfdelingOfGroepAsync(Guid internetaakId, ITAUser user);

    /// <summary>
    /// Same rule as above, for callers that only have the id of a klantcontact. The user needs access to at least one
    /// internetaak that was caused by the klantcontact; a klantcontact without interne taak is not accessible
    /// for non-beheerders.
    /// </summary>
    Task GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync(Guid klantcontactId, ITAUser user);

    /// <summary>
    /// Same rule as above, for callers that only have the nummer of the interne taak. Looks the interne taak up by nummer.
    /// When the nummer matches no single interne taak there is nothing to authorize, so the guard passes and the
    /// caller reports "not found".
    /// </summary>
    Task GuardAgainstGeenLidVanAfdelingOfGroepVoorInternetaakNummerAsync(string internetaakNummer, ITAUser user);

    /// <summary>
    /// Same rule as above, for callers that only have the nummer of the aanleidinggevend klantcontact of the interne taak.
    /// When that does not match exactly one interne taak the guard passes (not found, or ambiguous: the caller reports it).
    /// </summary>
    Task GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactNummerAsync(string klantcontactNummer, ITAUser user);

    /// <summary>
    /// Throws <see cref="InterneTaakAfhandeling.Common.Exceptions.GeenToegangException"/> if the user is not
    /// a functioneel beheerder and does not belong to the requested afdeling or groep (used for the worklist per afdeling/groep).
    /// </summary>
    Task GuardAgainstGeenToegangTotAfdelingOfGroepAsync(string afdelingOfGroepNaam, ITAUser user);
}
