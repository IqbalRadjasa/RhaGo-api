using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using RhaGo.Api.Data;
using RhaGo.Api.DTOs;
using RhaGo.Api.Models;

namespace RhaGo.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class OrdersController(AppDbContext dbContext) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<OrderResponse>> CreateOder([FromBody] CreateOrderRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return BadRequest(new { message = "Order must contain at least one item." });
        }

        if (request.Items.Any(i => i.ProductId <= 0 || i.Quantity <= 0))
        {
            return BadRequest(new { message = "Each item requires a valid productId and quantity greater than 0" });
        }

        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized(new { message = "User identifier missing from token." });
        }

        var requestedQuantities = request.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        var productIds = requestedQuantities.Keys.ToList();

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var products = await dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync();

        if (products.Count != productIds.Count)
        {
            return NotFound(new { message = "one or more products were not found." });
        }

        var order = new Order
        {
            UserId = userId,
            Status = "Pending"
        };

        decimal totalAmount = 0m;
        var itemResponses = new List<OrderItemResponse>();

        foreach (var product in products)
        {
            var qty = requestedQuantities[product.Id];

            if (!product.IsActive)
            {
                return BadRequest(new { message = $"Product '{product.Name}' is not available." });
            }

            if (product.StockQuantity < qty)
            {
                return BadRequest(new
                {
                    message = $"Insufficient stock for '{product.Name}'. Available: '{product.StockQuantity}'"
                });
            }

            product.StockQuantity -= qty;
            var lineTotal = product.Price * qty;
            totalAmount += lineTotal;

            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                Quantity = qty,
                UnitPrice = product.Price
            });

            itemResponses.Add(new OrderItemResponse(
                product.Id,
                product.Name,
                qty,
                product.Price,
                lineTotal
            ));
        }

        order.TotalAmount = totalAmount;

        dbContext.Orders.Add(order);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        var response = new OrderResponse(
            order.Id,
            order.CreatedAtUtc,
            order.Status,
            order.TotalAmount,
            itemResponses
        );

        return CreatedAtAction(nameof(GetMyOrders), response);
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<OrderResponse>>> GetMyOrders()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");

        if (!int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized(new { message = "User identifier missing from token." });
        }

        var orders = await dbContext.Orders
            .AsNoTracking()
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .Select(o => new OrderResponse(
                o.Id,
                o.CreatedAtUtc,
                o.Status,
                o.TotalAmount,
                o.Items.Select(oi => new OrderItemResponse(
                    oi.ProductId,
                    oi.Product.Name,
                    oi.Quantity,
                    oi.UnitPrice,
                    oi.UnitPrice * oi.Quantity
                )).ToList()
            ))
            .ToListAsync();

        return Ok(orders);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderResponse>> CancelOrder(int id)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized(new { message = "User identifier missing from token." });
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var order = await dbContext.Orders
            .Include(o => o.Items)
                .ThenInclude(oi => oi.Product)
            .FirstOrDefaultAsync(o => o.Id == id && o.UserId == userId);

        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        if (string.Equals(order.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { message = "Order is already cancelled" });
        }

        if (!string.Equals(order.Status, "Pending", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = $"Order with status '{order.Status}' cannot be cancelled." });
        }

        foreach (var item in order.Items)
        {
            item.Product.StockQuantity += item.Quantity;
        }

        order.Status = "Cancelled";

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        var response = new OrderResponse(
            order.Id,
            order.CreatedAtUtc,
            order.Status,
            order.TotalAmount,
            order.Items.Select(oi => new OrderItemResponse(
                oi.ProductId,
                oi.Product.Name,
                oi.Quantity,
                oi.UnitPrice,
                oi.UnitPrice * oi.Quantity
            )).ToList()
        );

        return Ok(response);
    }
}