// BusyBee.API/DTOs/Orders/CreateOrderRequest.cs
namespace BusyBee.API.DTOs.Orders
{
    public class CreateOrderRequest
    {
        public int WorkId { get; set; }
        public string? Description { get; set; }
        public decimal Price { get; set; }
    }
}
