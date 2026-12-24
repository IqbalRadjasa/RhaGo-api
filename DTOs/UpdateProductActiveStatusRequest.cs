namespace RhaGo.Api.DTOs;

public record UpdateProductActiveStatusRequest(
    bool IsActive = false
);