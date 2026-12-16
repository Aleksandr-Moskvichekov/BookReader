using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Requests.Books;
using BookReader.Responses.Books;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace TestBookReader;

public class BooksControllerTests
{
    [Fact]
    public async Task GetCatalog_AppliesSearchGenreAndYearFilters()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var otherAuthor = ControllerTestSupport.CreateUser("other@example.com", UserRole.Author);
        db.Users.AddRange(author, otherAuthor);
        await db.SaveChangesAsync();
        var fantasy = new Genre { Name = "Fantasy" };
        var romance = new Genre { Name = "Romance" };
        db.Genres.AddRange(fantasy, romance);
        var target = ControllerTestSupport.CreateBook(author, "A Star Journey", publishYear: 2022);
        target.Genres.Add(fantasy);
        var wrongGenre = ControllerTestSupport.CreateBook(author, "A Star Romance", publishYear: 2022);
        wrongGenre.Genres.Add(romance);
        var wrongYear = ControllerTestSupport.CreateBook(otherAuthor, "A Star Past", publishYear: 1990);
        wrongYear.Genres.Add(fantasy);
        db.Books.AddRange(target, wrongGenre, wrongYear);
        await db.SaveChangesAsync();
        var controller = CreateController(db);

        var result = await controller.GetCatalog(
            "  STAR ", [fantasy.Id, fantasy.Id], null, 2000, 2030, "title", "ASC", 1, 20);

        var response = GetCatalogResponse(result);
        var item = Assert.Single(response.Items);
        Assert.Equal(target.Title, item.Title);
        Assert.Equal(author.DisplayName, item.Author);
        Assert.Equal(["Fantasy"], item.Genres);
        Assert.Equal(1, response.TotalCount);
    }

    [Theory]
    [InlineData(0, 20, null, null, null, "title", "asc")]
    [InlineData(1, 0, null, null, null, "title", "asc")]
    [InlineData(1, 20, 0, null, null, "title", "asc")]
    [InlineData(1, 20, null, 2030, 2020, "title", "asc")]
    [InlineData(1, 20, null, null, null, "title", "sideways")]
    [InlineData(1, 20, null, null, null, "author", "asc")]
    public async Task GetCatalog_RejectsInvalidQueryParameters(
        int page,
        int pageSize,
        int? year,
        int? yearFrom,
        int? yearTo,
        string sortBy,
        string sortDirection)
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);

        var result = await controller.GetCatalog(null, null, year, yearFrom, yearTo, sortBy, sortDirection, page, pageSize);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetCatalog_RejectsOffsetAboveIntMaxValue()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);

        var result = await controller.GetCatalog(null, null, null, null, null, "title", "asc", int.MaxValue, 100);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetCatalog_CapsPageSizeAndSortsByYear()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        db.Books.AddRange(
            ControllerTestSupport.CreateBook(author, "New", publishYear: 2020),
            ControllerTestSupport.CreateBook(author, "Old", publishYear: 1990));
        await db.SaveChangesAsync();
        var controller = CreateController(db);

        var response = GetCatalogResponse(await controller.GetCatalog(null, null, null, null, null, "year", "asc", 1, 200));

        Assert.Equal(100, response.PageSize);
        Assert.Equal(["Old", "New"], response.Items.Select(book => book.Title));
    }

    [Fact]
    public async Task GetCatalog_UsesIdAsStableTieBreakerAcrossPages()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        db.Books.AddRange(
            ControllerTestSupport.CreateBook(author, "Third", publishYear: 2020),
            ControllerTestSupport.CreateBook(author, "First", publishYear: 2020),
            ControllerTestSupport.CreateBook(author, "Second", publishYear: 2020));
        await db.SaveChangesAsync();
        var expectedIds = await db.Books.OrderBy(book => book.Id).Select(book => book.Id).ToListAsync();
        var controller = CreateController(db);

        var pageIds = new List<int>();
        for (var page = 1; page <= expectedIds.Count; page++)
        {
            var response = GetCatalogResponse(await controller.GetCatalog(
                null, null, null, null, null, "year", "asc", page, 1));
            pageIds.AddRange(response.Items.Select(book => book.Id));
        }

        Assert.Equal(expectedIds, pageIds);
    }

    [Fact]
    public async Task CreateBook_RejectsBlankTitle()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);

        var result = await controller.CreateBook(CreateRequest("  "), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateBook_WithoutUserClaimReturnsUnauthorized()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.CreateBook(CreateRequest("Book"), CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task CreateBook_RejectsMissingGenre()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, author.Id);

        var result = await controller.CreateBook(CreateRequest("Book", genreIds: [123]), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.Books.ToListAsync());
    }

    [Fact]
    public async Task CreateBook_TrimsTitleAndUsesCurrentUserAsAuthor()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var genre = new Genre { Name = "Fantasy" };
        db.Genres.Add(genre);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, author.Id);

        var result = await controller.CreateBook(CreateRequest("  Book  ", [genre.Id]), CancellationToken.None);

        Assert.IsType<CreatedAtActionResult>(result);
        var book = await db.Books.Include(item => item.Genres).SingleAsync();
        Assert.Equal("Book", book.Title);
        Assert.Equal(author.Id, book.AuthorId);
        Assert.Equal(genre.Id, Assert.Single(book.Genres).Id);
    }

    [Fact]
    public async Task UpdateBook_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, author.Id);

        var result = await controller.UpdateBook(404, CreateRequest("Book"), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task UpdateBook_ForbidsNonOwner()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        var other = ControllerTestSupport.CreateUser("other@example.com", UserRole.Author);
        db.Users.AddRange(owner, other);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, other.Id);

        var result = await controller.UpdateBook(book.Id, CreateRequest("Changed"), CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal("Book", book.Title);
    }

    [Fact]
    public async Task UpdateBook_RejectsMissingGenre()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UpdateBook(book.Id, CreateRequest("Changed", [123]), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Book", book.Title);
    }

    [Fact]
    public async Task UpdateBook_UpdatesMetadata()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var firstGenre = new Genre { Name = "First" };
        var secondGenre = new Genre { Name = "Second" };
        db.Genres.AddRange(firstGenre, secondGenre);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Old");
        book.Genres.Add(firstGenre);
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UpdateBook(book.Id, CreateRequest("  New  ", [secondGenre.Id]), CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        var updated = await db.Books.Include(item => item.Genres).SingleAsync();
        Assert.Equal("New", updated.Title);
        Assert.Equal(Assert.Single(updated.Genres).Id, secondGenre.Id);
    }

    [Fact]
    public async Task DeleteBook_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 7);

        var result = await controller.DeleteBook(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteBook_ForbidsNonOwner()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        var other = ControllerTestSupport.CreateUser("other@example.com", UserRole.Author);
        db.Users.AddRange(owner, other);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, other.Id);

        var result = await controller.DeleteBook(book.Id, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteBook_WhenStorageFailsReturnsBadGatewayAndPreservesBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.CoverKey = "shared-key";
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "shared-key" });
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("storage unavailable") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBook(book.Id, CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result);
        Assert.Equal(502, problem.StatusCode);
        Assert.Single(await db.Books.ToListAsync());
        Assert.Equal(["shared-key"], storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteBook_WhenSecondStorageDeleteFails_ReconcilesDeletedDatabaseReferences()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "deleted-file" });
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Epub, StorageKey = "failed-file" });
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        storage.DeleteExceptions["failed-file"] = new IOException("storage unavailable");
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBook(book.Id, CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result);
        Assert.Equal(502, problem.StatusCode);
        var preserved = await db.Books.Include(item => item.Files).SingleAsync();
        Assert.Single(preserved.Files);
        Assert.Equal("failed-file", Assert.Single(preserved.Files).StorageKey);
        Assert.Contains("deleted-file", storage.DeletedKeys);
        Assert.Contains("failed-file", storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteBook_DeletesDistinctStorageKeysAndBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.CoverKey = "cover-key";
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "book-file" });
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Epub, StorageKey = "book-file" });
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBook(book.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.Books.ToListAsync());
        Assert.Equal(2, storage.DeletedKeys.Count);
        Assert.Contains("cover-key", storage.DeletedKeys);
        Assert.Contains("book-file", storage.DeletedKeys);
    }

    private static BooksController CreateController(
        BookReader.Data.ApplicationDbContext db,
        FakeFileStorageService? storage = null) =>
        new(db, storage ?? new FakeFileStorageService(), NullLogger<BooksController>.Instance);

    private static BookCatalogResponse GetCatalogResponse(ActionResult<BookCatalogResponse> result) =>
        Assert.IsType<BookCatalogResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static BookWriteRequest CreateRequest(string title, List<int>? genreIds = null) => new()
    {
        Title = title,
        Description = "Description",
        PublishYear = 2024,
        GenreIds = genreIds ?? []
    };
}
