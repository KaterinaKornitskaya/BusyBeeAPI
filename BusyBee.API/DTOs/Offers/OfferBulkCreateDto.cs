using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BusyBee.API.DTOs.Offers
{
    public class OfferBulkCreateDto
    {
        [Required]
        public List<int> WorkIds { get; set; } = new();

        // ті ж опциональні поля застосуємо до кожного Offer
        public decimal? Price { get; set; }
        public string? Description { get; set; }
        public string? PlannedDurationIso { get; set; } // інколи зручно передавати як ISO-рядок
        public List<int>? CityIds { get; set; }
    }
}

