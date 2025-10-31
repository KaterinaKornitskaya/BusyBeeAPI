namespace BusyBee.API.DTOs.Offers
{
    // DTO для карточки в поиске
    public class ProOfferCardDto
    {
        public int OfferId { get; set; }
        public int SpecialistId { get; set; }
        public string SpecialistName { get; set; } = "";
        public string? SpecialistAvatar { get; set; }
        public string WorkName { get; set; } = "";
        public int WorkId { get; set; }
        public decimal Price { get; set; }
        public string? Description { get; set; }
        public List<int> CityIds { get; set; } = new();
        public List<string> PhotoUrls { get; set; } = new();
        public string? Phone { get; set; }
        public string? Email { get; set; }
    }
}
