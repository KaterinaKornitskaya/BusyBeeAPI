using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using BusyBee.API.DTOs.API;        // ApiResponse, StatusInfo, MetaInfo
using BusyBee.API.DTOs.Offers;     // OfferDto, ProOfferCardDto, SpecialistPublicDto
using BusyBee.DataAccess;
using BusyBee.Domain.Models;

namespace BusyBee.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OfferController : ControllerBase
    {
        private readonly BusyBeeDBContext _db;

        public OfferController(BusyBeeDBContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        // ======== ФОТО УТИЛИТЫ (как у тебя) ========

        private static string GetPhotosFolderAbs(int offerId)
        {
            // …/wwwroot/offer-photos/{offerId}
            var root = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var folder = Path.Combine(root, "offer-photos", offerId.ToString());
            return folder;
        }

        private static string ToPhotoUrl(int offerId, string fileName)
        {
            // публичный URL (обслуживается UseStaticFiles)
            return $"/offer-photos/{offerId}/{fileName}";
        }

        private static List<string> ListOfferPhotoUrls(int offerId)
        {
            var folder = GetPhotosFolderAbs(offerId);
            if (!Directory.Exists(folder)) return new List<string>();
            var files = Directory.GetFiles(folder)
                .Select(Path.GetFileName)
                .Where(fn => !string.IsNullOrWhiteSpace(fn))
                .Select(fn => ToPhotoUrl(offerId, fn!))
                .ToList();
            return files;
        }

        // ======== МАППИНГ В ВНУТРЕННИЙ DTO ========

        private static OfferDto ToDto(Offer o) => new OfferDto
        {
            Id = o.Id,
            WorkId = o.Work.Id,
            WorkName = o.Work.Name,
            Price = o.Price,
            Description = o.Description,
            PlannedDuration = o.PlannedDuration,
            CityIds = o.Cities.Select(c => c.Id).ToList(),
            PhotoUrls = ListOfferPhotoUrls(o.Id)
        };

        // ======== ИДЕНТИФИКАЦИЯ ТЕКУЩЕГО СПЕЦІАЛІСТА ========

        private string? GetEmailFromUser() =>
            User.FindFirst(ClaimTypes.Email)?.Value
            ?? User.Identity?.Name;

        private async Task<Specialist?> GetCurrentSpecialistAsync()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                           ?? User.FindFirstValue("sub");
            var email = User.FindFirstValue(ClaimTypes.Email);
            var userName = User.Identity?.Name
                           ?? User.FindFirstValue("unique_name")
                           ?? User.FindFirstValue(ClaimTypes.Name);

            var user = await _db.Users
                .FirstOrDefaultAsync(u =>
                    (!string.IsNullOrEmpty(userId)   && u.Id == userId) ||
                    (!string.IsNullOrEmpty(email)    && u.Email == email) ||
                    (!string.IsNullOrEmpty(userName) && u.UserName == userName)
                );

            if (user == null) return null;

            var specialist = await _db.Specialists
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.User.Id == user.Id);

            return specialist;
        }

        // ======== ПУБЛИЧНЫЕ ЭНДПОЙНТЫ ДЛЯ КАТАЛОГА / ПРОФИЛЯ ========

        /// <summary>
        /// Публічний пошук офферів для каталогу фахівців.
        /// GET /api/Offer/public-search?q=манікюр&workId=&cityId=&take=&skip=
        /// </summary>
        [AllowAnonymous]
        [HttpGet("public-search")]
        public async Task<IActionResult> PublicSearch(
            [FromQuery] string? q,
            [FromQuery] int? workId,
            [FromQuery] int? cityId,
            [FromQuery] int take = 30,
            [FromQuery] int skip = 0)
        {
            try
            {
                var query = _db.Offers
                    .Include(o => o.Work)
                    .Include(o => o.Specialist).ThenInclude(s => s.User)
                    .Include(o => o.Cities)
                    .AsQueryable();

                if (workId is int wid) query = query.Where(o => o.Work.Id == wid);

                if (!string.IsNullOrWhiteSpace(q))
                {
                    var term = q.Trim().ToLower();
                    query = query.Where(o =>
                        o.Work.Name.ToLower().Contains(term) ||
                        (o.Description != null && o.Description.ToLower().Contains(term)));
                }

                if (cityId is int cid)
                    query = query.Where(o => o.Cities.Any(c => c.Id == cid));

                var list = await query
                    .OrderBy(o => o.Work.Name)
                    .Skip(skip)
                    .Take(Math.Clamp(take, 1, 100))
                    .ToListAsync();

                var data = list.Select(o => new ProOfferCardDto
                {
                    OfferId = o.Id,
                    SpecialistId = o.Specialist.Id,
                    SpecialistName = o.Specialist.User.FullName ?? o.Specialist.User.UserName ?? "Фахівець",
                    SpecialistAvatar = o.Specialist.User.AvatarUrl,
                    WorkName = o.Work.Name,
                    WorkId = o.Work.Id,
                    Price = o.Price,
                    Description = o.Description,
                    CityIds = o.Cities.Select(c => c.Id).ToList(),
                    PhotoUrls = ListOfferPhotoUrls(o.Id),
                    Phone = o.Specialist.User.PhoneNumber,
                    Email = o.Specialist.User.Email
                }).ToList();

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = data
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Search error: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });
            }
        }

        /// <summary>
        /// Публічний профіль фахівця з його послугами.
        /// GET /api/Offer/specialist/{id}
        /// </summary>
        [AllowAnonymous]
        [HttpGet("specialist/{id:int}")]
        public async Task<IActionResult> SpecialistPublic(int id)
        {
            try
            {
                // 1) сам фахівець (з користувачем)
                var spec = await _db.Specialists
                    .Include(s => s.User)
                    .FirstOrDefaultAsync(s => s.Id == id);

                if (spec == null)
                {
                    return NotFound(new ApiResponse<string>
                    {
                        Status = new StatusInfo { Code = 404, Message = "Specialist not found", IsSuccess = false },
                        Meta = new MetaInfo(HttpContext)
                    });
                }

                // 2) його оффери — окремим запитом
                var offers = await _db.Offers
                    .Include(o => o.Work)
                    .Include(o => o.Cities)
                    .Where(o => o.Specialist.Id == spec.Id)
                    .ToListAsync();

                var dto = new SpecialistPublicDto
                {
                    SpecialistId = spec.Id,
                    Name = spec.User.FullName ?? spec.User.UserName ?? "Фахівець",
                    AvatarUrl = spec.User.AvatarUrl,   // ✅ только это свойство
                    Phone = spec.User.PhoneNumber,
                    Email = spec.User.Email,
                    Offers = offers.Select(o => new ProOfferCardDto
                    {
                        OfferId = o.Id,
                        SpecialistId = spec.Id,
                        SpecialistName = null,
                        SpecialistAvatar = null,
                        WorkName = o.Work.Name,
                        WorkId = o.Work.Id,
                        Price = o.Price,
                        Description = o.Description,
                        CityIds = o.Cities.Select(c => c.Id).ToList(),
                        PhotoUrls = ListOfferPhotoUrls(o.Id)
                    }).ToList()
                };


                return Ok(new ApiResponse<SpecialistPublicDto>
                {
                    Status = new StatusInfo { Code = 200, Message = "OK", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = dto
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Error: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });
            }
        }


        // ======== CRUD ДЛЯ СПЕЦІАЛІСТА (твой код как был) ========

        /// <summary>
        /// Створити один Offer (зв'язати поточного спеціаліста з одним Work).
        /// </summary>
        [Authorize(Roles = "specialist")]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] OfferCreateDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status400BadRequest,
                        Message = "Invalid request",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }

            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                {
                    return BadRequest(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status400BadRequest,
                            Message = "Specialist not found for current user",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                var work = await _db.Works.FindAsync(dto.WorkId);
                if (work == null)
                {
                    return NotFound(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status404NotFound,
                            Message = $"Work with id {dto.WorkId} not found",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                var price = dto.Price ?? 0m;
                var planned = dto.PlannedDuration ?? DateTime.UtcNow.AddDays(7);

                var offer = new Offer
                {
                    Price = price,
                    Description = dto.Description,
                    PlannedDuration = planned,
                    Work = work,
                    Specialist = specialist,
                    Cities = new List<City>()
                };

                if (dto.CityIds is { Count: > 0 })
                {
                    var cities = await _db.Cities
                        .Where(c => dto.CityIds.Contains(c.Id))
                        .ToListAsync();
                    offer.Cities.AddRange(cities);
                }

                _db.Offers.Add(offer);
                await _db.SaveChangesAsync();

                await _db.Entry(offer).Reference(o => o.Work).LoadAsync();
                await _db.Entry(offer).Collection(o => o.Cities).LoadAsync();

                return Ok(new ApiResponse<OfferDto>
                {
                    Status = new StatusInfo { Code = StatusCodes.Status200OK, Message = "Offer created successfully", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = ToDto(offer)
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status500InternalServerError,
                        Message = $"Error creating offer: {ex.Message}",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        /// <summary>
        /// Масове створення кількох Offer за раз.
        /// </summary>
        [Authorize(Roles = "specialist")]
        [HttpPost("bulk")]
        public async Task<IActionResult> CreateBulk([FromBody] OfferBulkCreateDto dto)
        {
            if (!ModelState.IsValid || dto.WorkIds.Count == 0)
            {
                return BadRequest(new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status400BadRequest,
                        Message = "Invalid request",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }

            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                {
                    return BadRequest(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status400BadRequest,
                            Message = "Specialist not found for current user",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                var works = await _db.Works
                    .Where(w => dto.WorkIds.Contains(w.Id))
                    .ToListAsync();

                if (works.Count == 0)
                {
                    return NotFound(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status404NotFound,
                            Message = "No works found for provided ids",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                DateTime? planned = null;
                if (!string.IsNullOrWhiteSpace(dto.PlannedDurationIso))
                {
                    if (DateTime.TryParse(dto.PlannedDurationIso, out var parsed))
                        planned = parsed.ToUniversalTime();
                }

                var created = new List<int>();
                foreach (var w in works)
                {
                    var offer = new Offer
                    {
                        Price = dto.Price ?? 0m,
                        Description = dto.Description,
                        PlannedDuration = planned ?? DateTime.UtcNow.AddDays(7),
                        Work = w,
                        Specialist = specialist,
                        Cities = new List<City>()
                    };

                    if (dto.CityIds is { Count: > 0 })
                    {
                        var cities = await _db.Cities
                            .Where(c => dto.CityIds.Contains(c.Id))
                            .ToListAsync();
                        offer.Cities.AddRange(cities);
                    }

                    _db.Offers.Add(offer);
                    created.Add(w.Id);
                }

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status200OK,
                        Message = "Offers created successfully",
                        IsSuccess = true
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = new { workIds = created, count = created.Count }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status500InternalServerError,
                        Message = $"Error creating offers: {ex.Message}",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        /// <summary>
        /// Мої спеціалізації (список Offer поточного спеціаліста).
        /// </summary>
        [Authorize(Roles = "specialist")]
        [HttpGet("my")]
        public async Task<IActionResult> GetMyOffers()
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                {
                    return BadRequest(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status400BadRequest,
                            Message = "Specialist not found",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                var offers = await _db.Offers
                    .Include(o => o.Work)
                    .Include(o => o.Cities)
                    .Where(o => o.Specialist.Id == specialist.Id)
                    .ToListAsync();

                var data = offers.Select(ToDto).ToList();

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status200OK,
                        Message = "Offers retrieved",
                        IsSuccess = true
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = data
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status500InternalServerError,
                        Message = $"Error retrieving offers: {ex.Message}",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        /// <summary>
        /// Мої спеціалізації update.
        /// </summary>
        [Authorize(Roles = "specialist")]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] UpdateOfferRequest dto)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return BadRequest(new ApiResponse<string>
                    {
                        Status = new StatusInfo { Code = 400, Message = "Specialist not found", IsSuccess = false },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });

                var offer = await _db.Offers
                    .Include(o => o.Cities)
                    .Include(o => o.Specialist)
                    .Include(o => o.Work)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (offer == null || offer.Specialist.Id != specialist.Id)
                    return NotFound(new ApiResponse<string>
                    {
                        Status = new StatusInfo { Code = 404, Message = "Offer not found", IsSuccess = false },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });

                offer.Price = dto.Price ?? offer.Price;
                offer.Description = dto.Description ?? offer.Description;
                offer.PlannedDuration = dto.PlannedDuration ?? offer.PlannedDuration;

                if (dto.CityIds != null)
                {
                    offer.Cities.Clear();
                    if (dto.CityIds.Count > 0)
                    {
                        var cities = await _db.Cities.Where(c => dto.CityIds.Contains(c.Id)).ToListAsync();
                        foreach (var c in cities) offer.Cities.Add(c);
                    }
                }

                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<OfferDto>
                {
                    Status = new StatusInfo { Code = 200, Message = "Offer updated", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = ToDto(offer)
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Error updating offer: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        /// <summary>
        /// Видалити свою спеціалізацію.
        /// </summary>
        [Authorize(Roles = "specialist")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                {
                    return BadRequest(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status400BadRequest,
                            Message = "Specialist not found",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                var offer = await _db.Offers
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (offer == null || offer.Specialist.Id != specialist.Id)
                {
                    return NotFound(new ApiResponse<string>
                    {
                        Status = new StatusInfo
                        {
                            Code = StatusCodes.Status404NotFound,
                            Message = "Offer not found",
                            IsSuccess = false
                        },
                        Meta = new MetaInfo(HttpContext),
                        Data = null
                    });
                }

                _db.Offers.Remove(offer);
                await _db.SaveChangesAsync();

                return Ok(new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status200OK,
                        Message = "Offer deleted",
                        IsSuccess = true
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new ApiResponse<string>
                {
                    Status = new StatusInfo
                    {
                        Code = StatusCodes.Status500InternalServerError,
                        Message = $"Error deleting offer: {ex.Message}",
                        IsSuccess = false
                    },
                    Meta = new MetaInfo(HttpContext),
                    Data = null
                });
            }
        }

        // ======== ФОТО: ЗАГРУЗКА / УДАЛЕНИЕ ========

        [Authorize(Roles = "specialist")]
        [HttpPost("{id:int}/photos")]
        public async Task<IActionResult> UploadPhotos(int id, [FromForm] List<IFormFile> files)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return BadRequest(new ApiResponse<string> { Status = new StatusInfo { Code = 400, Message = "Specialist not found", IsSuccess = false }, Meta = new MetaInfo(HttpContext) });

                var offer = await _db.Offers
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (offer == null || offer.Specialist.Id != specialist.Id)
                    return NotFound(new ApiResponse<string> { Status = new StatusInfo { Code = 404, Message = "Offer not found", IsSuccess = false }, Meta = new MetaInfo(HttpContext) });

                if (files == null || files.Count == 0)
                    return Ok(new ApiResponse<object>
                    {
                        Status = new StatusInfo { Code = 200, Message = "No files", IsSuccess = true },
                        Meta = new MetaInfo(HttpContext),
                        Data = new { count = 0, urls = Array.Empty<string>() }
                    });

                var folder = GetPhotosFolderAbs(id);
                Directory.CreateDirectory(folder);

                var savedUrls = new List<string>();
                foreach (var f in files)
                {
                    if (f.Length == 0) continue;
                    if (!f.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) continue;

                    var safeName = Path.GetFileName(f.FileName);
                    var fileName = $"{Guid.NewGuid()}_{safeName}";
                    var full = Path.Combine(folder, fileName);

                    using (var stream = System.IO.File.Create(full))
                        await f.CopyToAsync(stream);

                    savedUrls.Add(ToPhotoUrl(id, fileName));
                }

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo { Code = 200, Message = "Uploaded", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = new { count = savedUrls.Count, urls = savedUrls }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Upload error: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });
            }
        }

        [Authorize(Roles = "specialist")]
        [HttpDelete("{id:int}/photos/{file}")]
        public async Task<IActionResult> DeletePhoto(int id, string file)
        {
            try
            {
                var specialist = await GetCurrentSpecialistAsync();
                if (specialist == null)
                    return BadRequest(new ApiResponse<string> { Status = new StatusInfo { Code = 400, Message = "Specialist not found", IsSuccess = false }, Meta = new MetaInfo(HttpContext) });

                var offer = await _db.Offers
                    .Include(o => o.Specialist)
                    .FirstOrDefaultAsync(o => o.Id == id);

                if (offer == null || offer.Specialist.Id != specialist.Id)
                    return NotFound(new ApiResponse<string> { Status = new StatusInfo { Code = 404, Message = "Offer not found", IsSuccess = false }, Meta = new MetaInfo(HttpContext) });

                var folder = GetPhotosFolderAbs(id);
                var safeName = Path.GetFileName(file);
                var full = Path.Combine(folder, safeName);
                if (System.IO.File.Exists(full)) System.IO.File.Delete(full);

                return Ok(new ApiResponse<object>
                {
                    Status = new StatusInfo { Code = 200, Message = "Deleted", IsSuccess = true },
                    Meta = new MetaInfo(HttpContext),
                    Data = new { file = safeName }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new ApiResponse<string>
                {
                    Status = new StatusInfo { Code = 500, Message = $"Delete error: {ex.Message}", IsSuccess = false },
                    Meta = new MetaInfo(HttpContext)
                });
            }
        }
    }
}
