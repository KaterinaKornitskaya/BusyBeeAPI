using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BusyBee.API.DTOs.Offers
{
    public class OfferCreateDto
    {
        [Required]
        public int WorkId { get; set; }

        // опционально — можна передавати з фронта, або лишити дефолти на контролері
        public decimal? Price { get; set; }
        public string? Description { get; set; }
        public DateTime? PlannedDuration { get; set; }

        // якщо треба прив'язувати міста — id міст (можна не передавати)
        public List<int>? CityIds { get; set; }
    }
}

