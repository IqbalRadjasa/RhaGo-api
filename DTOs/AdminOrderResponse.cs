namespace RhaGo.Api.DTOs;

public record AdminOrderResponse(
    int Id,
    int UserId,
    string CustomerEmail,
    DateTime CreatedAtUtc,
    string Status,
    decimal TotalAmount,
    IReadOnlyList<OrderItemResponse> Items
);