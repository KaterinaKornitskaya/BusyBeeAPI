namespace BusyBee.API.DTOs.Offers
{
    public class OfferDto
    {
        public int Id { get; set; }
        public int WorkId { get; set; }
        public string WorkName { get; set; } = "";
        public decimal Price { get; set; }
        public string? Description { get; set; }
        public DateTime? PlannedDuration { get; set; }
        public List<int> CityIds { get; set; } = new();
        public List<string> PhotoUrls { get; set; } = new();
    }
}
