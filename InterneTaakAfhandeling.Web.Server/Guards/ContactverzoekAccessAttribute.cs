namespace InterneTaakAfhandeling.Web.Server.Guards;

public enum AccessTarget
{
    Internetaak,
    Klantcontact,
    InternetaakNummer,
    KlantcontactNummer,
    AfdelingOfGroep
}

// It works on a contactverzoek and must be authorized: the user must be a functioneel beheerder
// or belong to an afdeling/groep the contactverzoek is assigned to.
[AttributeUsage(AttributeTargets.Method)]
public sealed class ContactverzoekAccessAttribute(AccessTarget target) : Attribute
{
    public AccessTarget Target { get; } = target;
}

// Marks an action on the contactverzoek routes as deliberately not checked.
[AttributeUsage(AttributeTargets.Method)]
public sealed class ContactverzoekAccessNotRequiredAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
