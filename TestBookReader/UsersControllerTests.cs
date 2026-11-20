using System.Text;
using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Requests.Users;
using BookReader.Responses.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace TestBookReader;

public class UsersControllerTests
{
    [Fact]
    public async Task GetProfile_ReturnsNotFoundWhenUserDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();

        var result = await CreateController(db).GetProfile(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetProfile_ReturnsProfileWithoutAvatarUrlWhenNoAvatarExists()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var result = await CreateController(db).GetProfile(user.Id, CancellationToken.None);

        var profile = Assert.IsType<PublicUserProfileResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(user.DisplayName, profile.DisplayName);
        Assert.Null(profile.AvatarUrl);
    }

    [Fact]
    public async Task GetProfile_ReturnsPresignedAvatarUrl()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        user.AvatarKey = "avatars/reader.png";
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { PresignedUrl = "https://storage.example/avatar" };

        var result = await CreateController(db, storage).GetProfile(user.Id, CancellationToken.None);

        var profile = Assert.IsType<PublicUserProfileResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("https://storage.example/avatar", profile.AvatarUrl);
    }

    [Fact]
    public async Task GetProfile_IgnoresPresignedUrlFailure()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        user.AvatarKey = "avatars/reader.png";
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { PresignedUrlException = new IOException("storage unavailable") };

        var result = await CreateController(db, storage).GetProfile(user.Id, CancellationToken.None);

        var profile = Assert.IsType<PublicUserProfileResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Null(profile.AvatarUrl);
    }

    [Fact]
    public async Task UpdateProfile_RejectsWhitespaceDisplayName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        var result = await controller.UpdateProfile(new UpdateProfileRequest { DisplayName = "  " }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task UpdateProfile_ReturnsUnauthorizedWhenUserDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 404);

        var result = await controller.UpdateProfile(new UpdateProfileRequest { DisplayName = "Reader" }, CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task UpdateProfile_TrimsAndSavesDisplayName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.UpdateProfile(new UpdateProfileRequest { DisplayName = "  New Name  " }, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal("New Name", user.DisplayName);
    }

    [Fact]
    public async Task ChangePassword_ReturnsUnauthorizedWhenUserDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 404);

        var result = await controller.ChangePassword(
            new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "new-password" }, CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task ChangePassword_RejectsIncorrectCurrentPassword()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword("correct-password");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.ChangePassword(
            new ChangePasswordRequest { CurrentPassword = "wrong-password", NewPassword = "new-password" }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.True(BCrypt.Net.BCrypt.Verify("correct-password", user.PasswordHash));
    }

    [Fact]
    public async Task UploadAvatar_RejectsMissingOrEmptyFile()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        Assert.IsType<BadRequestObjectResult>(await controller.UploadAvatar(null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.UploadAvatar(
            new FakeFormFile("empty.png", "image/png", []), CancellationToken.None));
    }

    [Fact]
    public async Task UploadAvatar_ReturnsUnauthorizedWhenUserDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 404);

        var result = await controller.UploadAvatar(CreatePng(), CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task UploadAvatar_RejectsInvalidImage()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.UploadAvatar(
            new FakeFormFile("avatar.png", "image/png", [0, 1, 2]), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(storage.UploadedObjects);
    }

    [Fact]
    public async Task UploadAvatar_ReturnsBadGatewayWhenStorageUploadFails()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { UploadException = new IOException("upload failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.UploadAvatar(CreatePng(), CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(user.AvatarKey);
    }

    [Fact]
    public async Task UploadAvatar_ReplacesAvatarAndIgnoresOldAvatarDeleteFailure()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        user.AvatarKey = "old-avatar";
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("delete failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.UploadAvatar(CreatePng(), CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal("avatars/avatar.png", user.AvatarKey);
        Assert.Equal("old-avatar", Assert.Single(storage.DeletedKeys));
    }

    [Fact]
    public async Task DeleteAvatar_ReturnsUnauthorizedWhenUserDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 404);

        var result = await controller.DeleteAvatar(CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task DeleteAvatarWithoutKeyDoesNotCallStorage()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.DeleteAvatar(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteAvatar_ClearsKeyAndIgnoresStorageFailure()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        user.AvatarKey = "avatar";
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("delete failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.DeleteAvatar(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Null(user.AvatarKey);
        Assert.Equal("avatar", Assert.Single(storage.DeletedKeys));
    }

    [Fact]
    public async Task GetFavorites_ReturnsUnauthorizedWithoutUserClaim()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.GetFavorites();

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(int.MaxValue, 100)]
    public async Task GetFavorites_RejectsInvalidPagination(int page, int pageSize)
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.GetFavorites(page, pageSize);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task AddFavorite_ReturnsUnauthorizedWithoutUserClaim()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        Assert.IsType<UnauthorizedResult>(await controller.AddFavorite(1, CancellationToken.None));
    }

    [Fact]
    public async Task AddFavorite_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        Assert.IsType<NotFoundResult>(await controller.AddFavorite(404, CancellationToken.None));
    }

    [Fact]
    public async Task AddFavorite_IsIdempotent()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(user, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        Assert.IsType<NoContentResult>(await controller.AddFavorite(book.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.AddFavorite(book.Id, CancellationToken.None));

        Assert.Single(await db.UserFavorites.ToListAsync());
    }

    [Fact]
    public async Task GetFavorites_ReturnsOnlyCurrentUsersFavorites()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        var other = ControllerTestSupport.CreateUser("other@example.com");
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();
        var ownBook = ControllerTestSupport.CreateBook(user, "Own favorite");
        var otherBook = ControllerTestSupport.CreateBook(other, "Other favorite");
        db.Books.AddRange(ownBook, otherBook);
        await db.SaveChangesAsync();
        db.UserFavorites.AddRange(
            new UserFavorite { User = user, Book = ownBook },
            new UserFavorite { User = other, Book = otherBook });
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.GetFavorites();

        var response = Assert.IsType<UserBookListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("Own favorite", Assert.Single(response.Items).Title);
        Assert.NotNull(response.Items[0].AddedToFavoritesAt);
    }

    [Fact]
    public async Task RemoveFavorite_ReturnsUnauthorizedWithoutUserClaim()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        Assert.IsType<UnauthorizedResult>(await controller.RemoveFavorite(1, CancellationToken.None));
    }

    [Fact]
    public async Task GetHistory_ReturnsUnauthorizedWithoutUserClaim()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        Assert.IsType<UnauthorizedResult>((await controller.GetHistory()).Result);
    }

    [Fact]
    public async Task GetHistory_ReturnsCurrentUsersHistoryNewestFirst()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        var other = ControllerTestSupport.CreateUser("other@example.com");
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();
        var oldBook = ControllerTestSupport.CreateBook(user, "Old");
        var newBook = ControllerTestSupport.CreateBook(other, "New");
        db.Books.AddRange(oldBook, newBook);
        await db.SaveChangesAsync();
        db.UserBookHistories.AddRange(
            new UserBookHistory { User = user, Book = oldBook, LastAccessedAt = DateTime.UtcNow.AddDays(-1) },
            new UserBookHistory { User = user, Book = newBook, LastAccessedAt = DateTime.UtcNow },
            new UserBookHistory { User = other, Book = oldBook, LastAccessedAt = DateTime.UtcNow.AddDays(1) });
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.GetHistory();

        var response = Assert.IsType<UserBookListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(["New", "Old"], response.Items.Select(book => book.Title));
        Assert.All(response.Items, book => Assert.NotNull(book.LastAccessedAt));
    }

    [Fact]
    public async Task GetMyBooks_ReturnsUnauthorizedWithoutUserClaim()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        Assert.IsType<UnauthorizedResult>((await controller.GetMyBooks()).Result);
    }

    [Fact]
    public async Task GetMyBooks_ReturnsOnlyBooksAuthoredByCurrentUser()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var other = ControllerTestSupport.CreateUser("other@example.com", UserRole.Author);
        db.Users.AddRange(author, other);
        await db.SaveChangesAsync();
        db.Books.AddRange(
            ControllerTestSupport.CreateBook(author, "Own book"),
            ControllerTestSupport.CreateBook(other, "Other book"));
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, author.Id);

        var result = await controller.GetMyBooks();

        var response = Assert.IsType<UserBookListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("Own book", Assert.Single(response.Items).Title);
    }

    private static UsersController CreateController(
        BookReader.Data.ApplicationDbContext db,
        FakeFileStorageService? storage = null) =>
        new(db, storage ?? new FakeFileStorageService(), NullLogger<UsersController>.Instance);

    private static FakeFormFile CreatePng() =>
        new("avatar.png", "image/png", Convert.FromHexString("89504e470d0a1a0a"));
}
