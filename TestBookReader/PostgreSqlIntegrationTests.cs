using System.Security.Cryptography;
using System.Text;
using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Recuests.Auth;
using BookReader.Requests.Users;
using BookReader.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace TestBookReader;

[Collection(PostgreSqlCollection.Name)]
public class PostgreSqlIntegrationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task AdminUserService_SearchUsesCaseInsensitivePostgresIlike()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        db.Users.AddRange(
            CreateUser("reader@example.com", "Mila Reader", UserRole.User),
            CreateUser("admin@example.com", "Administrator", UserRole.Admin));
        await db.SaveChangesAsync();

        var response = await new AdminUserService(db).GetUsersAsync("MILA", null, null, 1, 10);

        Assert.Equal(1, response.TotalCount);
        Assert.Equal("reader@example.com", Assert.Single(response.Users).Email);
    }

    [Fact]
    public async Task AuthService_RefreshRotatesTokenAndRevokesPreviousToken()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var user = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        const string oldToken = "original-refresh-token";
        var oldRefreshToken = CreateRefreshToken(user, oldToken);
        db.RefreshTokens.Add(oldRefreshToken);
        await db.SaveChangesAsync();
        var service = CreateAuthService(db);

        var response = await service.RefreshAsync(oldToken);

        Assert.NotEqual(oldToken, response.RefreshToken);
        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.Id == oldRefreshToken.Id)).RevokedAt);
        var newTokenHash = HashRefreshToken(response.RefreshToken);
        Assert.True(await db.RefreshTokens.AnyAsync(token => token.TokenHash == newTokenHash && token.RevokedAt == null));
        Assert.Equal(user.Id, response.User.Id);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("banned")]
    public async Task AuthService_RejectsExpiredRevokedOrBannedRefreshToken(string state)
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var user = CreateUser("reader@example.com", "Reader", UserRole.User);
        if (state == "banned")
            user.IsBanned = true;
        db.Users.Add(user);
        await db.SaveChangesAsync();
        const string rawToken = "invalid-refresh-token";
        var refreshToken = CreateRefreshToken(user, rawToken);
        if (state == "expired")
            refreshToken.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        if (state == "revoked")
            refreshToken.RevokedAt = DateTime.UtcNow.AddMinutes(-1);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<AppException>(() => CreateAuthService(db).RefreshAsync(rawToken));

        Assert.Equal(401, exception.StatusCode);
    }

    [Fact]
    public async Task AuthService_LogoutRevokesMatchingRefreshToken()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var user = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        const string tokenToRevoke = "logout-refresh-token";
        var target = CreateRefreshToken(user, tokenToRevoke);
        var other = CreateRefreshToken(user, "unrelated-refresh-token");
        db.RefreshTokens.AddRange(target, other);
        await db.SaveChangesAsync();

        await CreateAuthService(db).LogoutAsync(tokenToRevoke);

        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.Id == target.Id)).RevokedAt);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.Id == other.Id)).RevokedAt);
    }

    [Fact]
    public async Task BookRatingsController_DeleteRatingExecutesDeleteOnPostgres()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var author = CreateUser("author@example.com", "Author", UserRole.Author);
        var reader = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var rating = new Rating { Book = book, User = reader, Score = 4 };
        db.Ratings.Add(rating);
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller, reader.Id);

        var result = await controller.DeleteRating(book.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.Ratings.ToListAsync());
    }

    [Fact]
    public async Task UsersController_ChangePasswordRevokesTokensAndIncrementsTokenVersion()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var user = CreateUser("reader@example.com", "Reader", UserRole.User);
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword("old-password");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var activeToken = CreateRefreshToken(user, "active-token");
        var revokedToken = CreateRefreshToken(user, "previously-revoked-token");
        revokedToken.RevokedAt = DateTime.UtcNow.AddMinutes(-1);
        db.RefreshTokens.AddRange(activeToken, revokedToken);
        await db.SaveChangesAsync();
        var controller = new UsersController(db, new FakeFileStorageService(), NullLogger<UsersController>.Instance);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.ChangePassword(
            new ChangePasswordRequest { CurrentPassword = "old-password", NewPassword = "new-password" },
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.True(BCrypt.Net.BCrypt.Verify("new-password", user.PasswordHash));
        Assert.Equal(1, user.TokenVersion);
        Assert.NotNull((await db.RefreshTokens.AsNoTracking().SingleAsync(token => token.Id == activeToken.Id)).RevokedAt);
        var persistedRevokedAt = (await db.RefreshTokens.AsNoTracking()
            .SingleAsync(token => token.Id == revokedToken.Id)).RevokedAt;
        Assert.Equal(revokedToken.RevokedAt!.Value.Ticks / 10, persistedRevokedAt!.Value.Ticks / 10);
    }

    [Fact]
    public async Task UsersController_RemoveFavoriteExecutesDeleteOnPostgres()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var user = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(user, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        db.UserFavorites.Add(new UserFavorite { User = user, Book = book });
        await db.SaveChangesAsync();
        var controller = new UsersController(db, new FakeFileStorageService(), NullLogger<UsersController>.Instance);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.RemoveFavorite(book.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.UserFavorites.ToListAsync());
    }

    [Fact]
    public async Task BooksController_GetBookIncrementsViewsAndRecordsHistory()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var author = CreateUser("author@example.com", "Author", UserRole.Author);
        var reader = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new BooksController(db, new FakeFileStorageService(), NullLogger<BooksController>.Instance);
        ControllerTestSupport.SetUser(controller, reader.Id);

        var result = await controller.GetBook(book.Id, CancellationToken.None);

        var details = Assert.IsType<BookReader.Responses.Books.BookDetailsResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("Book", details.Title);
        Assert.Equal(1, details.ViewsCount);
        Assert.Equal(1, await db.Books.Where(item => item.Id == book.Id).Select(item => item.ViewsCount).SingleAsync());
        Assert.Contains(await db.UserBookHistories.ToListAsync(), history => history.UserId == reader.Id && history.BookId == book.Id);
    }

    [Fact]
    public async Task BooksController_GetBookDoesNotCountViewWhenCoverUrlCreationFails()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var author = CreateUser("author@example.com", "Author", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        book.CoverKey = "covers/book.jpg";
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { PresignedUrlException = new InvalidOperationException("signing failed") };
        var controller = new BooksController(db, storage, NullLogger<BooksController>.Instance);
        ControllerTestSupport.SetUser(controller);

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.GetBook(book.Id, CancellationToken.None));

        Assert.Equal(0, await db.Books.Where(item => item.Id == book.Id).Select(item => item.ViewsCount).SingleAsync());
    }

    [Fact]
    public async Task BooksController_GetBookRollsBackViewCountWhenHistorySaveFails()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var author = CreateUser("author@example.com", "Author", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new BooksController(db, new FakeFileStorageService(), NullLogger<BooksController>.Instance);
        ControllerTestSupport.SetUser(controller, userId: int.MaxValue);

        await Assert.ThrowsAsync<DbUpdateException>(() => controller.GetBook(book.Id, CancellationToken.None));

        Assert.Equal(0, await db.Books.Where(item => item.Id == book.Id).Select(item => item.ViewsCount).SingleAsync());
        Assert.Empty(await db.UserBookHistories.ToListAsync());
    }

    [Fact]
    public async Task BooksController_GetBookReturnsNotFoundWhenMissing()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var controller = new BooksController(db, new FakeFileStorageService(), NullLogger<BooksController>.Instance);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.GetBook(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task PostgreSqlSchema_EnforcesUniqueRatingPerUserAndBook()
    {
        await using var scope = await fixture.CreateDbScopeAsync();
        var db = scope.Db;
        var author = CreateUser("author@example.com", "Author", UserRole.Author);
        var reader = CreateUser("reader@example.com", "Reader", UserRole.User);
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        db.Ratings.Add(new Rating { Book = book, User = reader, Score = 4 });
        await db.SaveChangesAsync();
        db.Ratings.Add(new Rating { BookId = book.Id, UserId = reader.Id, Score = 3 });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private static AuthService CreateAuthService(BookReader.Data.ApplicationDbContext db)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "integration-test-secret-key-at-least-32-bytes",
                ["Jwt:Issuer"] = "BookReader.IntegrationTests",
                ["Jwt:Audience"] = "BookReader.IntegrationTests.Client",
                ["Jwt:ExpiresMinutes"] = "60",
                ["Jwt:RefreshTokenExpiresDays"] = "30"
            })
            .Build();
        return new AuthService(db, configuration);
    }

    private static User CreateUser(string email, string displayName, UserRole role) => new()
    {
        Email = email,
        DisplayName = displayName,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword("test-password"),
        Role = role
    };

    private static RefreshToken CreateRefreshToken(User user, string rawToken) => new()
    {
        User = user,
        UserId = user.Id,
        TokenHash = HashRefreshToken(rawToken),
        ExpiresAt = DateTime.UtcNow.AddDays(1)
    };

    private static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
