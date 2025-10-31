namespace BusyBee.API.DTOs.Offers
{
    // DTO для публічного профілю фахівця
    public class SpecialistPublicDto
    {
        public int SpecialistId { get; set; }
        public string Name { get; set; } = "";
        public string? AvatarUrl { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public List<ProOfferCardDto> Offers { get; set; } = new();
    }
}
