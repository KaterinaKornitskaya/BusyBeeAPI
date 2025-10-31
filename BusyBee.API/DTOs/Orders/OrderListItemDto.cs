// BusyBee.API/DTOs/Orders/OrderListItemDto.cs
using BusyBee.Domain.Models;

namespace BusyBee.API.DTOs.Orders
{
    public class OrderListItemDto
    {
        public int Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public OrderStatus Status { get; set; }

        public int WorkId { get; set; }
        public string WorkName { get; set; } = "";

        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = "";

        public int? SpecialistId { get; set; }
        public string? SpecialistName { get; set; }
    }
}

