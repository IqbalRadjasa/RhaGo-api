using System.Drawing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RhaGo.Api.Data;
using RhaGo.Api.DTOs;

namespace RhaGo.Api.Controllers;

[ApiController]
[Route("api/admin/orders")]
[Authorize(Roles = "Admin")]
public class AdminOrderController(AppDbContext dbContext) : ControllerBase
{
    private static readonly string[] AllowedStatuses = [
        "Pending",
        "Paid",
        "Shipped",
        "Cancelled"
    ];

    [HttpGet]
    public async Task<ActionResult<PagedResponse<AdminOrderResponse>>> GetAllOrders(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        var query = dbContext.Orders
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedFilter = status.Trim().ToLowerInvariant();
            query = query.Where(o => o.Status.ToLower() == normalizedFilter);
        }

        var totalCount = await query.CountAsync();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new AdminOrderResponse(
                o.Id,
                o.UserId,
                o.User.Email,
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

        return Ok(new PagedResponse<AdminOrderResponse>(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages
        ));
    }

    [HttpPatch("{id:int}/status")]
    public async Task<ActionResult<AdminOrderResponse>> UpdateOrderStatus(
        int id,
        [FromBody] UpdateOrderStatusRequest request)
    {
        var matchedStatus = AllowedStatuses.FirstOrDefault(s =>
            string.Equals(s, request.Status?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (matchedStatus is null)
        {
            return BadRequest(new
            {
                message = $"Invalid status. Allowed values: {string.Join(", ", AllowedStatuses)}."
            });
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var order = await dbContext.Orders
            .Include(o => o.User)
            .Include(o => o.Items)
                .ThenInclude(oi => oi.Product)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        var previousStatus = order.Status;

        if (string.Equals(previousStatus, matchedStatus, StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { message = $"Order already has status '{matchedStatus}'." });
        }

        if (string.Equals(previousStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "Cancelled orders cannot change status." });
        }

        if (string.Equals(matchedStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var item in order.Items)
            {
                item.Product.StockQuantity += item.Quantity;
            }
        }

        order.Status = matchedStatus;

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        var response = new AdminOrderResponse(
            order.Id,
            order.UserId,
            order.User.Email,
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