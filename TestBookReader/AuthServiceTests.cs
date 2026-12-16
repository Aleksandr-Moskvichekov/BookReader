using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BookReader.Data;
using BookReader.Data.Models;
using BookReader.Recuests.Auth;
using BookReader.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace TestBookReader;

public class AuthServiceTests
{
    private const string JwtSecret = "unit-test-secret-key-that-is-at-least-32-bytes-long";
    private const string JwtIssuer = "BookReader.Tests";
    private const string JwtAudience = "BookReader.Tests.Client";

    [Fact]
    public async Task RegisterAsync_NormalizesUserDataAndReturnsTokens()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var response = await service.RegisterAsync(new RegisterRequest
        {
            Email = "  Reader@Example.com ",
            Password = "password123",
            DisplayName = "  Reader Name  "
        });

        var user = await db.Users.SingleAsync();
        var refreshToken = await db.RefreshTokens.SingleAsync();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.Token);

        Assert.Equal("reader@example.com", user.Email);
        Assert.Equal("Reader Name", user.DisplayName);
        Assert.Equal(UserRole.User, user.Role);
        Assert.True(BCrypt.Net.BCrypt.Verify("password123", user.PasswordHash));
        Assert.Equal(user.Id, response.User.Id);
        Assert.Equal(user.Email, response.User.Email);
        Assert.Equal(UserRole.User.ToString(), response.User.Role);
        Assert.Equal(JwtIssuer, jwt.Issuer);
        Assert.Equal(JwtAudience, jwt.Audiences.Single());
        Assert.Equal(user.Id.ToString(), jwt.Claims.Single(claim => claim.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal(
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(response.RefreshToken))),
            refreshToken.TokenHash);
        Assert.True(response.ExpiresAt > DateTime.UtcNow);
        Assert.True(response.RefreshTokenExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task RegisterAsync_WhenEmailAlreadyExists_ThrowsConflict()
    {
        await using var db = CreateDbContext();
        db.Users.Add(CreateUser("reader@example.com"));
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.RegisterAsync(new RegisterRequest
        {
            Email = " READER@example.com ",
            Password = "password123",
            DisplayName = "Another Reader"
        }));

        Assert.Equal(409, exception.StatusCode);
        Assert.Single(await db.Users.ToListAsync());
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentialsReturnsTokens()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var response = await service.LoginAsync(new LoginRequest
        {
            Email = " READER@example.com ",
            Password = "password123"
        });

        Assert.Equal(user.Id, response.User.Id);
        Assert.Equal(user.Email, response.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(response.Token));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.Single(await db.RefreshTokens.ToListAsync());
    }

    [Fact]
    public async Task LoginAsync_WhenUserDoesNotExist_ThrowsUnauthorized()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "missing@example.com",
            Password = "password123"
        }));

        Assert.Equal(401, exception.StatusCode);
    }

    [Fact]
    public async Task LoginAsync_WhenPasswordIsIncorrect_ThrowsUnauthorized()
    {
        await using var db = CreateDbContext();
        db.Users.Add(CreateUser("reader@example.com"));
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "reader@example.com",
            Password = "incorrect-password"
        }));

        Assert.Equal(401, exception.StatusCode);
        Assert.Empty(await db.RefreshTokens.ToListAsync());
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsBanned_ThrowsForbidden()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com");
        user.IsBanned = true;
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "reader@example.com",
            Password = "password123"
        }));

        Assert.Equal(403, exception.StatusCode);
        Assert.Empty(await db.RefreshTokens.ToListAsync());
    }

    private static ApplicationDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static AuthService CreateService(ApplicationDbContext db)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = JwtSecret,
                ["Jwt:Issuer"] = JwtIssuer,
                ["Jwt:Audience"] = JwtAudience,
                ["Jwt:ExpiresMinutes"] = "60",
                ["Jwt:RefreshTokenExpiresDays"] = "30"
            })
            .Build();

        return new AuthService(db, configuration);
    }

    private static User CreateUser(string email) => new()
    {
        Email = email,
        DisplayName = "Reader Name",
        PasswordHash = BCrypt.Net.BCrypt.HashPassword("password123"),
        Role = UserRole.User
    };
}
