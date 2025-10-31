using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using BusyBee.API.DTOs.API;
using BusyBee.API.DTOs.Orders; // CreateOrderRequest, OrderListItemDto
using BusyBee.DataAccess;
using BusyBee.Domain.Models;

namespace BusyBee.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Produces("application/json")]
    public class OrderController : ControllerBase
    {
        private readonly BusyBeeDBContext _db;

        public OrderController(BusyBeeDBContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        // ===== helpers =====
        private string? GetUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ??
            User.FindFirstValue("sub");

        private string? GetEmail() =>
            User.FindFirstValue(ClaimTypes.Email);

        private async Task<Customer?> GetCurrentCustomerAsync()
        {
            var userId = GetUserId();
            var email = GetEmail();

            var user = await _db.Users.FirstOrDefaultAsync(u =>
                (!string.IsNullOrEmpty(userId) && u.Id == userId) ||
                (!string.IsNullOrEmpty(email)  && u.Email == email));

            if (user == null) return null;

            return await _db.Customers
                .Include(c => c.User)
                .FirstOrDefaultAsync(c => c.User.Id == user.Id);
        }

        private async Task<Specialist?> GetCurrentSpecialistAsync()
        {
            var userId = GetUserId();
            var email = GetEmail();

            var user = await _db.Users.FirstOrDefaultAsync(u =>
                (!string.IsNullOrEmpty(userId) && u.Id == userId) ||
                (!string.IsNullOrEmpty(email)  && u.Email == email));

            if (user == null) return null;

            return await _db.Specialists
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.User.Id == user.Id);
        }

        private static IActionResult ApiBadRequest(HttpContext ctx, string msg) =>
            new ObjectResult(new ApiResponse<string>
            {
                Status = new StatusInfo { Code = StatusCodes.Status400BadRequest, Message = msg, IsSuccess = false },
                Meta   = new MetaInfo(ctx),
                Data   = null
            })
            { StatusCode = StatusCodes.Status400BadRequest };

        private static IActionResult ApiNotFound(HttpContext ctx, string msg) =>
            new ObjectResult(new ApiResponse<string>
            {
                Status = new StatusInfo { Code = StatusCodes.Status404NotFound, Message = msg, IsSuccess = false },
                Meta   = new MetaInfo(ctx),
                Data   = null
            })
            { StatusCode = StatusCodes.Status404NotFound };

        // ===== endpoints =====

        /// <summary>Створити замовлення (роль: customer)</summary>
        [Authorize(Roles = "customer")]
        [HttpPost("create")]
        public async Task<IActionResult> Create([FromBody] CreateOrderRequest req)
        {
            if (req == null || req.WorkId <= 0)
                return ApiBadRequest(HttpContext, "Invalid request");

            try
            {
                var customer = await GetCurrentCustomerAsync();
                if (customer == null)
                    return ApiBadRequest(HttpContext, "Customer not found for current user");

                var work = await _db.Works.FindAsync(req.WorkId);
                if (work == null)
                    return ApiNotFound(HttpContext, $"Work {req.WorkId} not found");

                var order = new Order
                {
                    CreatedAt   = DateTime.UtcNow,
                    Description = req.Description,
                    Price       = req.Price,
                    Status      = OrderStatus.Pending,

                    Work       = work,
                    Customer   = customer,
                    Specialist = null,
                    EditedBy   = null
                };

                _db.Orders.Add(order);
                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order created", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = new { id = order.Id }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Мої замовлення (роль: customer)</summary>
        [Authorize(Roles = "customer")]
        [HttpGet("my")]
        public async Task<IActionResult> MyOrders()
        {
            try
            {
                var customer = await GetCurrentCustomerAsync();
                if (customer == null)
                    return ApiBadRequest(HttpContext, "Customer not found");

                var items = await _db.Orders
                    .Include(o => o.Work)
                    .Include(o => o.Customer).ThenInclude(c => c.User)
                    .Include(o => o.Specialist).ThenInclude(s => s.User)
                    .Where(o => o.Customer.Id == customer.Id)
                    .OrderByDescending(o => o.CreatedAt)
                    .Select(o => new OrderListItemDto
                    {
                        Id = o.Id,
                        CreatedAt = o.CreatedAt,
                        CompletedAt = o.CompletedAt,
                        Description = o.Description,
                        Price = o.Price,
                        Status = o.Status,

                        WorkId = o.Work.Id,
                        WorkName = o.Work.Name,

                        CustomerId = o.Customer.Id,
                        CustomerName =
                            (o.Customer.User.FullName != null && o.Customer.User.FullName != "")
                                ? o.Customer.User.FullName
                                : (o.Customer.User.UserName ?? o.Customer.User.Email ?? ""),

                        SpecialistId = (o.Specialist != null ? o.Specialist.Id : (int?)null),
                        SpecialistName = (o.Specialist != null)
                            ? ((o.Specialist.User.FullName != null && o.Specialist.User.FullName != "")
                                ? o.Specialist.User.FullName
                                : (o.Specialist.User.UserName ?? o.Specialist.User.Email ?? ""))
                            : null
                    })
                    .ToListAsync();

                return Ok(new ApiResponse<List<OrderListItemDto>>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Orders retrieved", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = items
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Мої замовлення в роботі (роль: specialist)</summary>
        [Authorize(Roles = "specialist")]
        [HttpGet("my-assigned")]
        public async Task<IActionResult> MyAssigned()
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return ApiBadRequest(HttpContext, "Specialist not found");

                var items = await _db.Orders
                    .Include(o => o.Work)
                    .Include(o => o.Customer).ThenInclude(c => c.User)
                    .Include(o => o.Specialist).ThenInclude(s => s.User)
                    .Where(o => o.Specialist != null && o.Specialist.Id == specialist.Id)
                    .OrderByDescending(o => o.CreatedAt)
                    .Select(o => new OrderListItemDto
                    {
                        Id = o.Id,
                        CreatedAt = o.CreatedAt,
                        CompletedAt = o.CompletedAt,
                        Description = o.Description,
                        Price = o.Price,
                        Status = o.Status,

                        WorkId = o.Work.Id,
                        WorkName = o.Work.Name,

                        CustomerId = o.Customer.Id,
                        CustomerName =
                            (o.Customer.User.FullName != null && o.Customer.User.FullName != "")
                                ? o.Customer.User.FullName
                                : (o.Customer.User.UserName ?? o.Customer.User.Email ?? ""),

                        SpecialistId = o.Specialist.Id,
                        SpecialistName =
                            (o.Specialist.User.FullName != null && o.Specialist.User.FullName != "")
                                ? o.Specialist.User.FullName
                                : (o.Specialist.User.UserName ?? o.Specialist.User.Email ?? "")
                    })
                    .ToListAsync();

                return Ok(new ApiResponse<List<OrderListItemDto>>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Assigned orders retrieved", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = items
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        /// <summary>Нові замовлення (Pending, без виконавця) — для фахівця</summary>
        [Authorize(Roles = "specialist")]
        [HttpGet("new")]
        public async Task<IActionResult> NewOrders([FromQuery] int? workId = null)
        {
            try
            {
                var q = _db.Orders
                    .Include(o => o.Work)
                    .Include(o => o.Customer).ThenInclude(c => c.User)
                    .Where(o => o.Status == OrderStatus.Pending && o.Specialist == null);

                if (workId.HasValue && workId.Value > 0)
                    q = q.Where(o => o.Work.Id == workId.Value);

                var items = await q
                    .OrderByDescending(o => o.CreatedAt)
                    .Select(o => new OrderListItemDto
                    {
                        Id = o.Id,
                        CreatedAt = o.CreatedAt,
                        CompletedAt = o.CompletedAt,
                        Description = o.Description,
                        Price = o.Price,
                        Status = o.Status,

                        WorkId = o.Work.Id,
                        WorkName = o.Work.Name,

                        CustomerId = o.Customer.Id,
                        CustomerName =
                            (o.Customer.User.FullName != null && o.Customer.User.FullName != "")
                                ? o.Customer.User.FullName
                                : (o.Customer.User.UserName ?? o.Customer.User.Email ?? "")
                    })
                    .ToListAsync();

                return Ok(new ApiResponse<List<OrderListItemDto>>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "New orders retrieved", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = items
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Взяти замовлення в роботу (роль: specialist)</summary>
        [Authorize(Roles = "specialist")]
        [HttpPost("{id:int}/accept")]
        public async Task<IActionResult> Accept(int id)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return ApiBadRequest(HttpContext, "Specialist not found");

                var order = await _db.Orders
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                    return ApiNotFound(HttpContext, "Order not found");

                if (order.Status != OrderStatus.Pending || order.Specialist != null)
                    return ApiBadRequest(HttpContext, "Order cannot be accepted");

                order.Specialist = specialist;
                order.Status = OrderStatus.InProgress;

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order accepted", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Завершити замовлення (роль: specialist)</summary>
        [Authorize(Roles = "specialist")]
        [HttpPost("{id:int}/complete")]
        public async Task<IActionResult> Complete(int id)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return ApiBadRequest(HttpContext, "Specialist not found");

                var order = await _db.Orders
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                    return ApiNotFound(HttpContext, "Order not found");

                if (order.Specialist == null || order.Specialist.Id != specialist.Id)
                    return ApiBadRequest(HttpContext, "You are not assigned to this order");

                if (order.Status != OrderStatus.InProgress)
                    return ApiBadRequest(HttpContext, "Order is not in progress");

                order.Status = OrderStatus.Completed;
                order.CompletedAt = DateTime.UtcNow;

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order completed", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Скасувати (клієнт), поки замовлення Pending і не призначене</summary>
        [Authorize(Roles = "customer")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Cancel(int id)
        {
            try
            {
                var customer = await GetCurrentCustomerAsync();
                if (customer == null)
                    return ApiBadRequest(HttpContext, "Customer not found");

                var order = await _db.Orders
                    .Include(o => o.Customer)
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                    return ApiNotFound(HttpContext, "Order not found");

                if (order.Customer.Id != customer.Id)
                    return ApiBadRequest(HttpContext, "It is not your order");

                if (order.Status != OrderStatus.Pending || order.Specialist != null)
                    return ApiBadRequest(HttpContext, "Order cannot be cancelled");

                order.Status = OrderStatus.Cancelled;
                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order cancelled", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        [Authorize(Roles = "customer")]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] UpdateOrderRequest req)
        {
            try
            {
                var customer = await GetCurrentCustomerAsync();
                if (customer == null)
                    return ApiBadRequest(HttpContext, "Customer not found");

                var order = await _db.Orders
                    .Include(o => o.Customer)
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                    return ApiNotFound(HttpContext, "Order not found");

                if (order.Customer.Id != customer.Id)
                    return ApiBadRequest(HttpContext, "It is not your order");

                if (order.Status != OrderStatus.Pending || order.Specialist != null)
                    return ApiBadRequest(HttpContext, "Order cannot be updated");

                if (req.Description != null) order.Description = req.Description.Trim();
                if (req.Price.HasValue) order.Price       = req.Price.Value;

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order updated", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        /// <summary>Відновити скасоване замовлення у статус Pending (роль: customer)</summary>
        [Authorize(Roles = "customer")]
        [HttpPost("{id:int}/restore")]
        public async Task<IActionResult> Restore(int id)
        {
            try
            {
                var customer = await GetCurrentCustomerAsync();
                if (customer == null)
                    return ApiBadRequest(HttpContext, "Customer not found");

                var order = await _db.Orders
                    .Include(o => o.Customer)
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (order == null)
                    return ApiNotFound(HttpContext, "Order not found");

                if (order.Customer.Id != customer.Id)
                    return ApiBadRequest(HttpContext, "It is not your order");

                if (order.Status != OrderStatus.Cancelled || order.Specialist != null)
                    return ApiBadRequest(HttpContext, "Order cannot be restored");

                order.Status = OrderStatus.Pending;
                order.CompletedAt = null;

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Order restored", IsSuccess = true },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status500InternalServerError, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta   = new MetaInfo(HttpContext),
                    Data   = null
                });
            }
        }

        // using-и: Claims, EF, ваші DTO/ApiResponse і т.д.

        [Authorize]
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;

            var order = await _db.Orders
                .Include(o => o.Work)
                .Include(o => o.Specialist).ThenInclude(s => s.User)
                .Include(o => o.Customer).ThenInclude(c => c.User)
                .FirstOrDefaultAsync(o => o.Id == id);

            if (order == null)
                return NotFound(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 404, Message = "Order not found", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });

            var isOwner = order.Customer?.User?.Id == uid || order.Customer?.User?.Email == email;
            var isPerformer = order.Specialist?.User?.Id == uid || order.Specialist?.User?.Email == email;

            if (!isOwner && !isPerformer)
                return Forbid();

            // Збираємо DTO як у ваших інших місцях
            var dto = new
            {
                id = order.Id,
                createdAt = order.CreatedAt,
                status = order.Status.ToString(),
                price = order.Price,
                description = order.Description,
                workId = order.Work?.Id,
                workName = order.Work?.Name,
                specialistId = order.Specialist?.Id,
                specialistName = order.Specialist?.User?.FullName ?? order.Specialist?.User?.UserName
            };

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = dto
            });
        }

    }
}
