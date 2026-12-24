namespace RhaGo.Api.DTOs;

public record UpdateProductFeaturedStatusRequest(
    bool IsFeatured = false
);