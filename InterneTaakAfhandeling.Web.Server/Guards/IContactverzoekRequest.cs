namespace InterneTaakAfhandeling.Web.Server.Guards;

/// <summary>
/// Implemented by request bodies that identify the interne taak they act on.
/// Lets <see cref="ContactverzoekAccessFilter"/> authorize on the id without per-endpoint code.
/// </summary>
public interface IContactverzoekRequest
{
    Guid InterneTaakId { get; }
}

/// <summary>
/// Implemented by request models that name the afdeling/groep whose worklist is requested.
/// </summary>
public interface IAfdelingOfGroepRequest
{
    string? NaamActor { get; }
}
