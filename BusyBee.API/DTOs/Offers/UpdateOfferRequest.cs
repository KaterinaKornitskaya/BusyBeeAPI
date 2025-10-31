namespace BusyBee.API.DTOs.Offers
{
    public class UpdateOfferRequest
    {
        public decimal? Price { get; set; }
        public string? Description { get; set; }
        public DateTime? PlannedDuration { get; set; }
        public List<int>? CityIds { get; set; }
    }
}
