namespace RhaGo.Api.Models;

public class Order
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Pending";
    public decimal TotalAmount { get; set; }

    public User User {get; set;} = null;
    public ICollection<OrderItem> Items {get; set;} = new List<OrderItem>();
}