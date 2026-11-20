using System.Text;
using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Responses.Books;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace TestBookReader;

public class BooksControllerFileTests
{
    [Fact]
    public async Task GetFiles_ReturnsNotFoundForMissingBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var result = await CreateController(db).GetFiles(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetFiles_ReturnsFilesOrderedByFormat()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "pdf", SizeBytes = 20 });
        book.Files.Add(new BookFile { Book = book, Format = BookFormat.Epub, StorageKey = "epub", SizeBytes = 30 });
        db.Books.Add(book);
        await db.SaveChangesAsync();

        var result = await CreateController(db).GetFiles(book.Id, CancellationToken.None);

        var files = Assert.IsAssignableFrom<IReadOnlyList<BookFileResponse>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal([BookFormat.Epub, BookFormat.Pdf], files.Select(file => file.Format));
        Assert.Equal([30, 20], files.Select(file => file.SizeBytes));
    }

    [Fact]
    public async Task UploadCover_RejectsMissingOrEmptyFile()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        Assert.IsType<BadRequestObjectResult>(await controller.UploadCover(1, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.UploadCover(1, new FakeFormFile("empty.jpg", "image/jpeg", []), CancellationToken.None));
    }

    [Fact]
    public async Task UploadCover_ReturnsNotFoundForMissingBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        var result = await controller.UploadCover(404, CreateJpeg(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task UploadCover_ForbidsNonOwner()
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

        var result = await controller.UploadCover(book.Id, CreateJpeg(), CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task UploadCover_RejectsInvalidImageSignature()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadCover(book.Id, new FakeFormFile("cover.jpg", "image/jpeg", [1, 2, 3]), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(storage.UploadedObjects);
    }

    [Fact]
    public async Task UploadCover_ReturnsBadGatewayWhenStorageUploadFails()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { UploadException = new IOException("storage unavailable") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadCover(book.Id, CreateJpeg(), CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(book.CoverKey);
    }

    [Fact]
    public async Task UploadCover_ReplacesExistingCoverAndIgnoresOldCoverDeleteFailure()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.CoverKey = "old-cover";
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("delete failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadCover(book.Id, CreateJpeg(), CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal("covers/cover.jpg", book.CoverKey);
        Assert.Equal("old-cover", Assert.Single(storage.DeletedKeys));
        Assert.Single(storage.UploadedObjects);
    }

    [Fact]
    public async Task DeleteCover_ReturnsNotFoundForMissingBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        var result = await controller.DeleteCover(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteCover_ForbidsNonOwner()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        var other = ControllerTestSupport.CreateUser("other@example.com", UserRole.Author);
        db.Users.AddRange(owner, other);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.CoverKey = "cover";
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, other.Id);

        var result = await controller.DeleteCover(book.Id, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteCoverWithoutExistingCoverDoesNotCallStorage()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteCover(book.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task DeleteCover_ClearsKeyAndIgnoresStorageFailure()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        book.CoverKey = "cover";
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("delete failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteCover(book.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Null(book.CoverKey);
        Assert.Equal("cover", Assert.Single(storage.DeletedKeys));
    }

    [Fact]
    public async Task UploadBookFile_RejectsMissingEmptyAndOversizedFiles()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        Assert.IsType<BadRequestObjectResult>(await controller.UploadBookFile(1, null, CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.UploadBookFile(1, new FakeFormFile("empty.pdf", "application/pdf", []), CancellationToken.None));
        Assert.Equal(413, Assert.IsType<ObjectResult>(await controller.UploadBookFile(
            1, new FakeFormFile("large.pdf", "application/pdf", [37], 50L * 1024 * 1024 + 1), CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task UploadBookFile_ReturnsNotFoundForMissingBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        var result = await controller.UploadBookFile(404, CreatePdf(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task UploadBookFile_ForbidsNonOwner()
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

        var result = await controller.UploadBookFile(book.Id, CreatePdf(), CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Theory]
    [InlineData("book.unknown", "application/octet-stream", "data")]
    [InlineData("book.pdf", "text/plain", "%PDF-1.7")]
    public async Task UploadBookFile_RejectsInvalidFormatOrMimeType(string fileName, string contentType, string content)
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadBookFile(book.Id,
            new FakeFormFile(fileName, contentType, Encoding.ASCII.GetBytes(content)), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(storage.UploadedObjects);
    }

    [Fact]
    public async Task UploadBookFile_ReturnsBadGatewayWhenStorageUploadFails()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { UploadException = new IOException("storage unavailable") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadBookFile(book.Id, CreatePdf(), CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Empty(await db.BookFiles.ToListAsync());
    }

    [Fact]
    public async Task UploadBookFile_UploadsPdfAndStoresMetadata()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.UploadBookFile(book.Id, CreatePdf(), CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        var response = Assert.IsType<BookFileResponse>(created.Value);
        var storedFile = await db.BookFiles.SingleAsync();
        Assert.Equal(BookFormat.Pdf, response.Format);
        Assert.Equal(BookFormat.Pdf, storedFile.Format);
        Assert.Equal(Encoding.ASCII.GetByteCount("%PDF-1.7"), storedFile.SizeBytes);
        Assert.Equal("books/book.pdf", storedFile.StorageKey);
        Assert.Equal("application/pdf", Assert.Single(storage.UploadedObjects).ContentType);
    }

    [Fact]
    public async Task DeleteBookFile_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, userId: 1);

        var result = await controller.DeleteBookFile(404, 1, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteBookFile_ForbidsNonOwner()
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

        var result = await controller.DeleteBookFile(book.Id, 1, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DeleteBookFile_ReturnsNotFoundForFileFromAnotherBook()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var firstBook = ControllerTestSupport.CreateBook(owner, "First");
        var secondBook = ControllerTestSupport.CreateBook(owner, "Second");
        var file = new BookFile { Book = firstBook, Format = BookFormat.Pdf, StorageKey = "file" };
        firstBook.Files.Add(file);
        db.Books.AddRange(firstBook, secondBook);
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBookFile(secondBook.Id, file.Id, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteBookFile_ReturnsBadGatewayWhenStorageFails()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        var file = new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "file" };
        book.Files.Add(file);
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService { DeleteException = new IOException("delete failed") };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBookFile(book.Id, file.Id, CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Single(await db.BookFiles.ToListAsync());
    }

    [Fact]
    public async Task DeleteBookFile_DeletesStorageAndDatabaseRecord()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com", UserRole.Author);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        var file = new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "file" };
        book.Files.Add(file);
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var storage = new FakeFileStorageService();
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteBookFile(book.Id, file.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal("file", Assert.Single(storage.DeletedKeys));
        Assert.Empty(await db.BookFiles.ToListAsync());
    }

    [Fact]
    public async Task GetBookFileDownloadUrl_ReturnsNotFoundForMissingFile()
    {
        await using var db = ControllerTestSupport.CreateDbContext();

        var result = await CreateController(db).GetBookFileDownloadUrl(1, 1, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetBookFileDownloadUrl_ReturnsPresignedUrl()
    {
        var data = await CreateDbWithBookFile();
        await using var db = data.Db;
        var storage = new FakeFileStorageService { PresignedUrl = "https://storage.example/presigned" };

        var result = await CreateController(db, storage).GetBookFileDownloadUrl(data.Book.Id, data.File.Id, CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result);
        Assert.Equal("https://storage.example/presigned", response.Value!.GetType().GetProperty("url")!.GetValue(response.Value));
        Assert.Equal(15, response.Value.GetType().GetProperty("expiresInMinutes")!.GetValue(response.Value));
    }

    [Fact]
    public async Task GetBookFileDownloadUrl_ReturnsBadGatewayWhenSigningFails()
    {
        var data = await CreateDbWithBookFile();
        await using var db = data.Db;
        var storage = new FakeFileStorageService { PresignedUrlException = new IOException("signing failed") };

        var result = await CreateController(db, storage).GetBookFileDownloadUrl(data.Book.Id, data.File.Id, CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task GetBookFileContent_ReturnsNotFoundForMissingFile()
    {
        await using var db = ControllerTestSupport.CreateDbContext();

        var result = await CreateController(db).GetBookFileContent(1, 1, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetBookFileContent_ReturnsBadGatewayWhenDownloadFails()
    {
        var data = await CreateDbWithBookFile();
        await using var db = data.Db;
        var storage = new FakeFileStorageService { DownloadException = new IOException("download failed") };

        var result = await CreateController(db, storage).GetBookFileContent(data.Book.Id, data.File.Id, CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task GetBookFileContent_ReturnsRangeEnabledFileAndRecordsHistory()
    {
        var data = await CreateDbWithBookFile();
        await using var db = data.Db;
        var storage = new FakeFileStorageService
        {
            DownloadContent = [10, 20, 30],
            DownloadContentType = "application/pdf"
        };
        var controller = CreateController(db, storage);
        ControllerTestSupport.SetUser(controller, data.Book.AuthorId);

        var result = await controller.GetBookFileContent(data.Book.Id, data.File.Id, CancellationToken.None);

        var fileResult = Assert.IsType<FileStreamResult>(result);
        Assert.True(fileResult.EnableRangeProcessing);
        Assert.Equal("application/pdf", fileResult.ContentType);
        Assert.Equal(storage.DownloadContent, await ReadContentAsync(fileResult));
        var history = await db.UserBookHistories.SingleAsync();
        Assert.Equal(data.Book.Id, history.BookId);
        Assert.Equal(data.Book.AuthorId, history.UserId);
    }

    private static BooksController CreateController(
        BookReader.Data.ApplicationDbContext db,
        FakeFileStorageService? storage = null) =>
        new(db, storage ?? new FakeFileStorageService(), NullLogger<BooksController>.Instance);

    private static FakeFormFile CreateJpeg() => new("cover.jpg", "image/jpeg", Convert.FromHexString("ffd8ff"));

    private static FakeFormFile CreatePdf() =>
        new("book.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.7"));

    private static async Task<byte[]> ReadContentAsync(FileStreamResult fileResult)
    {
        using var buffer = new MemoryStream();
        await fileResult.FileStream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    private static async Task<(BookReader.Data.ApplicationDbContext Db, Book Book, BookFile File)> CreateDbWithBookFile()
    {
        var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        var file = new BookFile { Book = book, Format = BookFormat.Pdf, StorageKey = "book.pdf", SizeBytes = 8 };
        book.Files.Add(file);
        db.Books.Add(book);
        await db.SaveChangesAsync();
        return (db, book, file);
    }
}
