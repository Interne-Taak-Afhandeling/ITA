using InterneTaakAfhandeling.Web.Server.Guards;
using InterneTaakAfhandeling.Common.ApiClients.OpenKlantApi.Models;

namespace InterneTaakAfhandeling.Web.Server.Features.KlantContact.CloseInterneTaakWithKlantContact
{
    public class RequestModel : IContactverzoekRequest
    {
        public required KlantcontactRequest KlantcontactRequest { get; set; }
        public required Guid AanleidinggevendKlantcontactUuid { get; set; }
        public Guid? PartijUuid { get; set; }
        public required Guid InterneTaakId { get; set; }
        public string? InterneNotitie { get; set; }
    }
}
