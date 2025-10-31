// DTOs/Feedback/FeedbackDto.cs
using System.ComponentModel.DataAnnotations;

namespace BusyBee.API.DTOs.Feedback
{
    public class FeedbackDto
    {
        public int Id { get; set; }
        public int Rating { get; set; }              // 1..5
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; }

        public int SpecialistId { get; set; }

        public string SpecialistName { get; set; } = "";
        public int WorkId { get; set; }
        public string WorkName { get; set; } = "";

    }

    // отзыв создаём «по заказу», чтобы была строгая проверка прав
    public class FeedbackCreateForOrderDto
    {
        public int OrderId { get; set; }
        [Range(1, 5)] public int Rating { get; set; }
        public string? Comment { get; set; }
    }

    public class FeedbackSummaryDto
    {
        public int SpecialistId { get; set; }
        public double Avg { get; set; }
        public int Count { get; set; }

        // средние по работам этого специалиста
        public List<WorkStat> ByWork { get; set; } = new();
        public class WorkStat
        {
            public int WorkId { get; set; }
            public string WorkName { get; set; } = "";
            public double Avg { get; set; }
            public int Count { get; set; }
        }
    }
}
