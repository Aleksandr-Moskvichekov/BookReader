using BookReader.Data;
using BookReader.Data.Models;
using BookReader.Services;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

public class AdminUserServiceTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task GetUsersAsync_WithInvalidPagination_ThrowsBadRequest(int page, int pageSize)
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.GetUsersAsync(null, null, null, page, pageSize));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task GetUsersAsync_WithNullCharacterInSearch_ThrowsBadRequest()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.GetUsersAsync("user\0name", null, null, 1, 10));

        Assert.Equal(400, exception.StatusCode);
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("99")]
    public async Task GetUsersAsync_WithUnknownRole_ThrowsBadRequest(string role)
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.GetUsersAsync(null, role, null, 1, 10));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task GetUsersAsync_FiltersByRoleAndBanStatusAndPaginates()
    {
        await using var db = CreateDbContext();
        db.Users.AddRange(
            CreateUser("reader1@example.com", UserRole.User),
            CreateUser("author@example.com", UserRole.Author),
            CreateUser("reader2@example.com", UserRole.User, isBanned: true));
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var page = await service.GetUsersAsync(null, "user", true, page: 1, pageSize: 1);

        var user = Assert.Single(page.Users);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.PageSize);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("reader2@example.com", user.Email);
        Assert.True(user.IsBanned);
    }

    [Fact]
    public async Task GetUsersAsync_ReturnsRequestedPageInIdOrder()
    {
        await using var db = CreateDbContext();
        db.Users.AddRange(
            CreateUser("first@example.com", UserRole.User),
            CreateUser("second@example.com", UserRole.User));
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var page = await service.GetUsersAsync(null, null, null, page: 2, pageSize: 1);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal("second@example.com", Assert.Single(page.Users).Email);
    }

    [Fact]
    public async Task GetUserAsync_WhenUserExists_ReturnsUserDetails()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.Author);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var response = await service.GetUserAsync(user.Id);

        Assert.Equal(user.Id, response.Id);
        Assert.Equal(user.Email, response.Email);
        Assert.Equal("Author", response.Role);
    }

    [Fact]
    public async Task GetUserAsync_WhenUserDoesNotExist_ThrowsNotFound()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.GetUserAsync(404));

        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task ChangeRoleAsync_ChangesRoleAndIncrementsTokenVersion()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var response = await service.ChangeRoleAsync(user.Id, "aUtHoR", adminUserId: 999);

        Assert.Equal("Author", response.Role);
        Assert.Equal(UserRole.Author, user.Role);
        Assert.Equal(1, user.TokenVersion);
    }

    [Fact]
    public async Task ChangeRoleAsync_WhenRoleIsUnchanged_DoesNotIncrementTokenVersion()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        await service.ChangeRoleAsync(user.Id, "User", adminUserId: 999);

        Assert.Equal(0, user.TokenVersion);
    }

    [Fact]
    public async Task ChangeRoleAsync_WhenRoleIsUnknown_ThrowsBadRequest()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.ChangeRoleAsync(1, "SuperAdmin", adminUserId: 999));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task ChangeRoleAsync_WhenUserDoesNotExist_ThrowsNotFound()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.ChangeRoleAsync(404, "Author", adminUserId: 999));

        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task ChangeRoleAsync_AdminCannotRemoveOwnAdminRole()
    {
        await using var db = CreateDbContext();
        var admin = CreateUser("admin@example.com", UserRole.Admin);
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.ChangeRoleAsync(admin.Id, "User", adminUserId: admin.Id));

        Assert.Equal(403, exception.StatusCode);
        Assert.Equal(UserRole.Admin, admin.Role);
    }

    [Fact]
    public async Task BanAsync_BansUserAndRevokesActiveRefreshTokens()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var activeToken = CreateRefreshToken(user, "active-token");
        var revokedToken = CreateRefreshToken(user, "revoked-token");
        revokedToken.RevokedAt = DateTime.UtcNow.AddMinutes(-1);
        db.RefreshTokens.AddRange(activeToken, revokedToken);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var response = await service.BanAsync(user.Id, "  abuse  ", adminUserId: 999);

        Assert.True(response.IsBanned);
        Assert.Equal("abuse", response.BanReason);
        Assert.NotNull(response.BannedAt);
        Assert.Equal(1, user.TokenVersion);
        Assert.NotNull(activeToken.RevokedAt);
        Assert.Equal(revokedToken.RevokedAt, (await db.RefreshTokens.SingleAsync(token => token.Id == revokedToken.Id)).RevokedAt);
    }

    [Fact]
    public async Task BanAsync_AdminCannotBanSelf()
    {
        await using var db = CreateDbContext();
        var admin = CreateUser("admin@example.com", UserRole.Admin);
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.BanAsync(admin.Id, "reason", adminUserId: admin.Id));

        Assert.Equal(403, exception.StatusCode);
        Assert.False(admin.IsBanned);
    }

    [Fact]
    public async Task BanAsync_WhenUserDoesNotExist_ThrowsNotFound()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.BanAsync(404, "reason", adminUserId: 999));

        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task BanAsync_CannotBanBootstrapAdmin()
    {
        await using var db = CreateDbContext();
        var admin = CreateUser("admin@example.com", UserRole.Admin);
        admin.IsBootstrapAdmin = true;
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.BanAsync(admin.Id, "reason", adminUserId: 999));

        Assert.Equal(403, exception.StatusCode);
        Assert.False(admin.IsBanned);
    }

    [Fact]
    public async Task BanAsync_RequiresNonEmptyReason()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.BanAsync(user.Id, "   ", adminUserId: 999));

        Assert.Equal(400, exception.StatusCode);
        Assert.False(user.IsBanned);
    }

    [Fact]
    public async Task UnbanAsync_ClearsBanData()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User, isBanned: true);
        user.BanReason = "abuse";
        user.BannedAt = DateTime.UtcNow.AddDays(-1);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var response = await service.UnbanAsync(user.Id);

        Assert.False(response.IsBanned);
        Assert.Null(response.BanReason);
        Assert.Null(response.BannedAt);
        Assert.False(user.IsBanned);
    }

    [Fact]
    public async Task UnbanAsync_WhenUserIsNotBanned_DoesNotChangeUser()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("reader@example.com", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new AdminUserService(db);

        var response = await service.UnbanAsync(user.Id);

        Assert.False(response.IsBanned);
        Assert.Equal(0, user.TokenVersion);
    }

    [Fact]
    public async Task UnbanAsync_WhenUserDoesNotExist_ThrowsNotFound()
    {
        await using var db = CreateDbContext();
        var service = new AdminUserService(db);

        var exception = await Assert.ThrowsAsync<AppException>(() => service.UnbanAsync(404));

        Assert.Equal(404, exception.StatusCode);
    }

    private static ApplicationDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static User CreateUser(string email, UserRole role, bool isBanned = false) => new()
    {
        Email = email,
        DisplayName = email.Split('@')[0],
        PasswordHash = "password-hash",
        Role = role,
        IsBanned = isBanned
    };

    private static RefreshToken CreateRefreshToken(User user, string hash) => new()
    {
        UserId = user.Id,
        User = user,
        TokenHash = hash,
        ExpiresAt = DateTime.UtcNow.AddDays(1)
    };
}
