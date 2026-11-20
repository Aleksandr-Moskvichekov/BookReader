using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Requests.Books;
using BookReader.Responses.Books;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

public class BookRatingsControllerTests
{
    [Fact]
    public async Task GetRating_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new BookRatingsController(db);

        var result = await controller.GetRating(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetRating_ForGuestReturnsAverageAndNoPersonalRating()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var reader = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        db.Ratings.AddRange(
            new Rating { Book = book, User = author, Score = 4 },
            new Rating { Book = book, User = reader, Score = 2 });
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.GetRating(book.Id, CancellationToken.None);

        var response = Assert.IsType<BookRatingResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(3.0, response.AverageRating);
        Assert.Equal(2, response.RatingCount);
        Assert.Null(response.MyRating);
    }

    [Fact]
    public async Task GetRating_ForBookWithoutRatingsReturnsNullAverage()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.GetRating(book.Id, CancellationToken.None);

        var response = Assert.IsType<BookRatingResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Null(response.AverageRating);
        Assert.Equal(0, response.RatingCount);
        Assert.Null(response.MyRating);
    }

    [Fact]
    public async Task GetRating_ForAuthenticatedUserReturnsPersonalRating()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var reader = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        db.Ratings.Add(new Rating { Book = book, User = reader, Score = 5 });
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller, reader.Id);

        var result = await controller.GetRating(book.Id, CancellationToken.None);

        var response = Assert.IsType<BookRatingResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(5, response.MyRating);
    }

    [Fact]
    public async Task SetRating_WithoutUserClaimReturnsUnauthorized()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.SetRating(1, new RateBookRequest { Score = 5 }, CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task SetRating_WhenBookDoesNotExistReturnsNotFound()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller, userId: 7);

        var result = await controller.SetRating(404, new RateBookRequest { Score = 5 }, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task SetRating_CreatesRatingForCurrentUser()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var reader = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller, reader.Id);

        var result = await controller.SetRating(book.Id, new RateBookRequest { Score = 4 }, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        var rating = await db.Ratings.SingleAsync();
        Assert.Equal(book.Id, rating.BookId);
        Assert.Equal(reader.Id, rating.UserId);
        Assert.Equal(4, rating.Score);
    }

    [Fact]
    public async Task SetRating_UpdatesExistingRating()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var reader = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.AddRange(author, reader);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Book");
        db.Books.Add(book);
        db.Ratings.Add(new Rating { Book = book, User = reader, Score = 2 });
        await db.SaveChangesAsync();
        var controller = new BookRatingsController(db);
        ControllerTestSupport.SetUser(controller, reader.Id);

        var result = await controller.SetRating(book.Id, new RateBookRequest { Score = 5 }, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(5, (await db.Ratings.SingleAsync()).Score);
        Assert.Single(await db.Ratings.ToListAsync());
    }
}
