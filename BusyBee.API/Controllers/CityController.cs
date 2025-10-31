using BusyBee.API.DTOs.API;
using BusyBee.DataAccess;
using BusyBee.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BusyBee.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CityController : ControllerBase
    {
        private readonly BusyBeeDBContext _db;
        public CityController(BusyBeeDBContext db) => _db = db;

        // Все активные города (для fallback)
        [HttpGet("all")]
        public async Task<IActionResult> All()
        {
            var list = await _db.Cities
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.Region })
                .ToListAsync();

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Cities", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = list
            });
        }

        // Поиск: /api/City/search?query=Одес /api/City/search?q=Одес&limit=10
        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery(Name = "query")] string? query, [FromQuery(Name = "q")] string? q, [FromQuery] int limit = 20)
        {
            var term = (query ?? q ?? "").Trim();
            var take = Math.Clamp(limit, 1, 50);

            var baseQ = _db.Cities
                .Where(c => c.IsActive);

            if (!string.IsNullOrEmpty(term))
            {
                // начинать с/содержит, регистронезависимо
                baseQ = baseQ.Where(c =>
                    EF.Functions.Like(c.Name, $"{term}%") ||
                    EF.Functions.Like(c.Name, $"% {term}%") ||
                    (c.Region != null && EF.Functions.Like(c.Region, $"{term}%"))
                );
            }

            var list = await baseQ
                .OrderBy(c => c.Name)
                .Take(take)
                .Select(c => new { c.Id, c.Name, c.Region })
                .ToListAsync();

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Cities search", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = list
            });
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> ById(int id)
        {
            var c = await _db.Cities.FindAsync(id);
            if (c == null || !c.IsActive)
            {
                return NotFound(new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status404NotFound, Message = "City not found", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }

            return Ok(new ApiResponse<object>
            {
                Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "City", IsSuccess = true },
                Meta = new MetaInfo(HttpContext),
                Data = new { c.Id, c.Name, c.Region }
            });
        }

        

    }
}

