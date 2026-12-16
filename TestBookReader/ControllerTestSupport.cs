using System.Security.Claims;
using BookReader.Data;
using BookReader.Data.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

internal static class ControllerTestSupport
{
    public static ApplicationDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    public static User CreateUser(string email, UserRole role = UserRole.User) => new()
    {
        Email = email,
        DisplayName = email.Split('@')[0],
        PasswordHash = "password-hash",
        Role = role
    };

    public static Book CreateBook(
        User author,
        string title,
        int publishYear = 2024,
        int viewsCount = 0,
        DateTime? createdAt = null) => new()
    {
        Title = title,
        Description = $"Description for {title}",
        PublishYear = publishYear,
        ViewsCount = viewsCount,
        CreatedAt = createdAt ?? DateTime.UtcNow,
        Author = author
    };

    public static void SetUser(
        ControllerBase controller,
        int? userId = null,
        string? role = null,
        string? displayName = null)
    {
        var claims = new List<Claim>();
        if (userId.HasValue)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()));
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role));
        if (displayName is not null)
            claims.Add(new Claim(ClaimTypes.Name, displayName));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
            }
        };
    }
}
