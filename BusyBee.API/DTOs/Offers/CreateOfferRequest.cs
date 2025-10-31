namespace BusyBee.API.DTOs.Offers
{
    public class CreateOfferRequest
    {
        public int WorkId { get; set; }
        public decimal Price { get; set; }
        public string? Description { get; set; }
        public DateTime? PlannedDuration { get; set; }
        public List<int>? CityIds { get; set; }
    }
}
