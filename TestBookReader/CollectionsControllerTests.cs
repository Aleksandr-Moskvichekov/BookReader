using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Responses.Books;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

public class CollectionsControllerTests
{
    [Fact]
    public async Task GetTopRated_OrdersRatedBooksBeforeUnratedBooks()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        var reader1 = ControllerTestSupport.CreateUser("reader1@example.com");
        var reader2 = ControllerTestSupport.CreateUser("reader2@example.com");
        db.Users.AddRange(author, reader1, reader2);
        await db.SaveChangesAsync();
        var highRated = ControllerTestSupport.CreateBook(author, "High");
        var lowRated = ControllerTestSupport.CreateBook(author, "Low");
        var unrated = ControllerTestSupport.CreateBook(author, "Unrated");
        db.Books.AddRange(highRated, lowRated, unrated);
        db.Ratings.AddRange(
            new Rating { Book = highRated, User = reader1, Score = 5 },
            new Rating { Book = lowRated, User = reader2, Score = 2 });
        await db.SaveChangesAsync();
        var controller = new CollectionsController(db);

        var result = await controller.GetTopRated();

        var response = GetResponse(result);
        Assert.Equal(["High", "Low", "Unrated"], response.Items.Select(book => book.Title));
        Assert.Null(response.Items[^1].AverageRating);
    }

    [Fact]
    public async Task GetPopular_OrdersByViewsDescending()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        db.Books.AddRange(
            ControllerTestSupport.CreateBook(author, "Less popular", viewsCount: 5),
            ControllerTestSupport.CreateBook(author, "Most popular", viewsCount: 50));
        await db.SaveChangesAsync();
        var controller = new CollectionsController(db);

        var response = GetResponse(await controller.GetPopular());

        Assert.Equal(["Most popular", "Less popular"], response.Items.Select(book => book.Title));
        Assert.Equal(50, response.Items[0].ViewsCount);
    }

    [Fact]
    public async Task GetNew_OrdersByCreationDateDescending()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var author = ControllerTestSupport.CreateUser("author@example.com", UserRole.Author);
        db.Users.Add(author);
        await db.SaveChangesAsync();
        db.Books.AddRange(
            ControllerTestSupport.CreateBook(author, "Old", createdAt: DateTime.UtcNow.AddDays(-5)),
            ControllerTestSupport.CreateBook(author, "New", createdAt: DateTime.UtcNow));
        await db.SaveChangesAsync();
        var controller = new CollectionsController(db);

        var response = GetResponse(await controller.GetNew());

        Assert.Equal(["New", "Old"], response.Items.Select(book => book.Title));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    public async Task GetPopular_WithNonPositivePaginationReturnsBadRequest(int page, int pageSize)
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CollectionsController(db);

        var result = await controller.GetPopular(page, pageSize);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetNew_RejectsOffsetAboveIntMaxValue()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CollectionsController(db);

        var result = await controller.GetNew(int.MaxValue, 100);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetTopRated_CapsPageSizeAtOneHundred()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CollectionsController(db);

        var response = GetResponse(await controller.GetTopRated(pageSize: 101));

        Assert.Equal(100, response.PageSize);
        Assert.Empty(response.Items);
    }

    private static BookCollectionResponse GetResponse(ActionResult<BookCollectionResponse> result) =>
        Assert.IsType<BookCollectionResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
}
