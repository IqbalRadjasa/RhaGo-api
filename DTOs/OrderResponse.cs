namespace RhaGo.Api.DTOs;

public record OrderItemResponse(
    int ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal
);

public record OrderResponse(
    int Id,
    DateTime CreatedAtUtc,
    string Status,
    decimal TotalAmount,
    IReadOnlyList<OrderItemResponse> Items
);