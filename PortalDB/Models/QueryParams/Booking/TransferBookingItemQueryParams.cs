using System.ComponentModel.DataAnnotations;
using PortalDB.Models.QueryParams.Universal;

namespace PortalDB.Models.QueryParams.Booking
{
    public class TransferBookingItemQueryParams : SoloQueryParams
    {
        [Required] public string SourceGroup { get; set; } = string.Empty;
        [Required] public string DestinationGroup { get; set; } = string.Empty;
    }
}
