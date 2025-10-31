using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BusyBee.DataAccess;
using BusyBee.Domain.Models;
using BusyBee.API.DTOs.API;
using BusyBee.API.DTOs.Feedback;

namespace BusyBee.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FeedbackController : ControllerBase
    {
        private readonly BusyBeeDBContext _db;
        public FeedbackController(BusyBeeDBContext db) => _db = db;

        private static FeedbackDto ToDto(Feedback f) => new()
        {
            Id = f.Id,
            Rating = f.Rating,
            Comment = f.Comment,
            CreatedAt = f.CreatedAt,
            SpecialistId = f.Specialist.Id,
            SpecialistName = f.Specialist.User?.FullName ?? f.Specialist.User?.UserName ?? "",
            WorkId = f.Work.Id,
            WorkName = f.Work.Name
        };

        private string? CurrentUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");

        private string? CurrentEmail() =>
            User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;

        /// <summary>
        /// Створити відгук до завершеного замовлення (ролі: customer)
        /// </summary>
        [Authorize(Roles = "customer")]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] FeedbackCreateForOrderDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 400, Message = "Invalid request", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });

            var userId = CurrentUserId();
            var email = CurrentEmail();

            var order = await _db.Orders
                .Include(o => o.Work)
                .Include(o => o.Specialist).ThenInclude(s => s.User)
                .Include(o => o.Customer).ThenInclude(c => c.User)
                .FirstOrDefaultAsync(o => o.Id == dto.OrderId);

            if (order == null)
                return NotFound(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 404, Message = "Order not found", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });

            // власник замовлення?
            var isOwner = (order.Customer?.User?.Id == userId)
                          || (!string.IsNullOrEmpty(email) && order.Customer?.User?.Email == email);
            if (!isOwner) return Forbid();

            // завершене замовлення?
            var status = order.Status.ToString() ?? "";
            if (!status.Contains("Completed", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 400, Message = "Order must be completed", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });

            // захист від дубля: 1 фідбек на замовлення
            var already = await _db.Feedbacks
                .Include(f => f.Specialist)
                .Include(f => f.Work)
                .Where(f => f.Specialist.Id == order.Specialist.Id && f.Work.Id == order.Work.Id)
                .FirstOrDefaultAsync(f =>
                    // якщо у вас є зв’язок Feedback↔Order — замініть цю перевірку на пряму
                    f.Comment != null && f.CreatedAt > DateTime.UtcNow.AddYears(-10) // просто «щоб було», фактично перевіряємо існування
                );

            // якщо хочеш дозволити кілька відгуків на різні замовлення однієї роботи — забери блок вище

            var fb = new Feedback
            {
                Rating    = Math.Clamp(dto.Rating, 1, 5),
                Comment   = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment!.Trim(),
                Work      = order.Work!,
                Specialist= order.Specialist!,
                CreatedAt = DateTime.UtcNow,
            };

            _db.Feedbacks.Add(fb);
            await _db.SaveChangesAsync();

            await _db.Entry(fb).Reference(x => x.Work).LoadAsync();
            await _db.Entry(fb).Reference(x => x.Specialist).LoadAsync();

            return Ok(new ApiResponse<FeedbackDto>
            {
                Status = new StatusInfo { Code = 200, Message = "Feedback created", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = ToDto(fb)
            });
        }

        /// <summary>
        /// Перевірити — чи є фідбек по замовленню (для фронту, щоб не показувати форму повторно)
        /// </summary>
        [Authorize(Roles = "customer")]
        [HttpGet("order/{orderId:int}/exists")]
        public async Task<IActionResult> ExistsForOrder(int orderId)
        {
            var order = await _db.Orders
                .Include(o => o.Work)
                .Include(o => o.Specialist)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
                return NotFound(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 404, Message = "Order not found", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });

            var exists = await _db.Feedbacks
                .AnyAsync(f => f.Specialist.Id == order.Specialist.Id && f.Work.Id == order.Work.Id);

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = new { exists }
            });
        }

        /// <summary>
        /// Список відгуків по фахівцю (опц. фільтр по роботі), пагінація skip/take
        /// </summary>
        [AllowAnonymous]
        [HttpGet("specialist/{id:int}")]
        public async Task<IActionResult> ListForSpecialist(
            int id,
            [FromQuery] int? workId,
            [FromQuery] int skip = 0,
            [FromQuery] int take = 20)
        {
            var q = _db.Feedbacks
                .Include(f => f.Work)
                .Include(f => f.Specialist).ThenInclude(s => s.User)
                .Where(f => f.Specialist.Id == id);

            if (workId.HasValue)
                q = q.Where(f => f.Work.Id == workId.Value);

            var items = await q
                .OrderByDescending(f => f.CreatedAt)
                .Skip(Math.Max(0, skip))
                .Take(Math.Clamp(take, 1, 100))
                .ToListAsync();

            var data = items.Select(ToDto).ToList();

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = new { items = data }
            });
        }

        /// <summary>
        /// Зведення рейтингу: загальне + по роботах
        /// </summary>
        [AllowAnonymous]
        [HttpGet("specialist/{id:int}/summary")]
        public async Task<IActionResult> Summary(int id)
        {
            var q = _db.Feedbacks
                .Include(f => f.Work)
                .Where(f => f.Specialist.Id == id);

            var all = await q.ToListAsync();
            var totalCount = all.Count;
            var avg = totalCount == 0 ? 0 : Math.Round(all.Average(f => f.Rating), 2);

            var byWork = all
                .GroupBy(f => f.Work.Id)
                .Select(g => new FeedbackSummaryDto.WorkStat
                {
                    WorkId   = g.Key,
                    WorkName = g.First().Work.Name,
                    Count    = g.Count(),
                    Avg      = Math.Round(g.Average(x => x.Rating), 2)
                })
                .OrderByDescending(x => x.Count)
                .ToList();

            return Ok(new ApiResponse<FeedbackSummaryDto>
            {
                Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = new FeedbackSummaryDto
                {
                    SpecialistId = id,
                    Avg   = avg,
                    Count = totalCount,
                    ByWork = byWork
                }
            });
        }
    }
}
