using BusyBee.API.DTOs.Auth;
using BusyBee.Domain.Interfaces;
using BusyBee.Domain.Models;
using BusyBee.Domain.Enums;
using BusyBee.DataAccess;                 // ✅ добавили
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;      // на случай Include/проверок

namespace BusyBee.API.Services
{
    public class AuthService
    {
        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;
        private readonly IConfiguration _configuration;
        private readonly BusyBeeDBContext _db;  // ✅ добавили контекст БД

        public AuthService(
            UserManager<User> userManager,
            SignInManager<User> signInManager,
            IConfiguration configuration,
            BusyBeeDBContext db)               // ✅ принять через DI
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _configuration = configuration;
            _db = db;                           // ✅ сохранить
        }

        public async Task<string?> AuthenticateAsync(LoginUserRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user == null)
                return null;

            var result = await _signInManager.CheckPasswordSignInAsync(user, request.Password, false);
            if (!result.Succeeded)
                return null;

            return await GenerateJwtToken(user);
        }

        public async Task<RegisterResult> RegisterAsync(RegisterUserRequest request)
        {
            if (request.UserRole == UserRole.admin)
            {
                return RegisterResult.Fail("Only an admin can register a new admin.");
            }

            var user = new User
            {
                UserName = request.UserName,
                Email = request.Email,
                FullName = request.FullName,
                PhoneNumber = request.PhoneNumber,
                LockoutEnabled = !request.RememberMe
            };

            var result = await _userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                var errors = result.Errors.Select(e => e.Description).ToArray();
                return RegisterResult.Fail(string.Join("; ", errors));
            }

            await _userManager.AddToRoleAsync(user, request.UserRole.ToString());

            // ✅ ВАЖНО: создать связанного доменного пользователя
            // чтобы OfferController мог найти Specialist по текущему пользователю
            if (request.UserRole == UserRole.specialist)
            {
                var hasSpec = await _db.Specialists.AnyAsync(s => s.User.Id == user.Id);
                if (!hasSpec)
                {
                    _db.Specialists.Add(new Specialist { User = user });
                    await _db.SaveChangesAsync();
                }
            }
            else if (request.UserRole == UserRole.customer)
            {
                // не обязательно, но логично симметрично завести Customer
                var hasCust = await _db.Customers.AnyAsync(c => c.User.Id == user.Id);
                if (!hasCust)
                {
                    _db.Customers.Add(new Customer { User = user });
                    await _db.SaveChangesAsync();
                }
            }

            return RegisterResult.Ok();
        }

        public async Task<string> GenerateJwtToken(User user)
        {
            var roles = await _userManager.GetRolesAsync(user);

            // ✅ эти клеймы уже отлично подходят для поиска на бэке
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),              // критично
                new Claim(ClaimTypes.Email, user.Email ?? ""),
                new Claim(ClaimTypes.Name, user.FullName ?? user.UserName ?? user.Email ?? "")
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddHours(2400), // как у тебя
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
