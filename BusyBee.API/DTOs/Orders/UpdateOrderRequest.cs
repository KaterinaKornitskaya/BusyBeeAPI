namespace BusyBee.API.DTOs.Orders
{
    public class UpdateOrderRequest
    {
        public string? Description { get; set; }
        public decimal? Price { get; set; }
    }
}
