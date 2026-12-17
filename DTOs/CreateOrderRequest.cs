namespace RhaGo.Api.DTOs;

public record CreateOrderItemRequest(
    int ProductId,
    int Quantity
);

public record CreateOrderRequest
(
    IReadOnlyList<CreateOrderItemRequest> Items
);
