using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Requests.Comments;
using BookReader.Responses.Comments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

public class CommentsControllerTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    public async Task GetComments_WithNonPositivePaginationReturnsBadRequest(int page, int pageSize)
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);

        var result = await controller.GetComments(1, page, pageSize);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetComments_RejectsOffsetAboveIntMaxValue()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);

        var result = await controller.GetComments(1, int.MaxValue, 100);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetComments_CapsPageSizeAndReturnsNewestFirst()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(user, "Book");
        db.Books.Add(book);
        db.Comments.AddRange(
            new Comment { Book = book, User = user, Text = "Old", CreatedAt = DateTime.UtcNow.AddDays(-1) },
            new Comment { Book = book, User = user, Text = "New", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);

        var result = await controller.GetComments(book.Id, page: 1, pageSize: 101);

        var response = Assert.IsType<CommentListResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(100, response.PageSize);
        Assert.Equal(2, response.TotalCount);
        Assert.Equal(["New", "Old"], response.Items.Select(comment => comment.Text));
        Assert.All(response.Items, comment => Assert.Equal(user.DisplayName, comment.DisplayName));
    }

    [Fact]
    public async Task GetComments_ReturnsNotFoundWhenBookDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);

        var result = await controller.GetComments(404);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task AddComment_WithoutNumericUserClaimReturnsUnauthorized()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller);

        var result = await controller.AddComment(1, new CreateCommentRequest { Text = "Comment" }, CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task AddComment_WhenBookDoesNotExistReturnsNotFound()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, userId: 7);

        var result = await controller.AddComment(404, new CreateCommentRequest { Text = "Comment" }, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task AddComment_RejectsWhitespaceText()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(user, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, user.Id);

        var result = await controller.AddComment(book.Id, new CreateCommentRequest { Text = "  " }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.Comments.ToListAsync());
    }

    [Fact]
    public async Task AddComment_TrimsTextAndReturnsCreatedResponse()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var user = ControllerTestSupport.CreateUser("reader@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(user, "Book");
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, user.Id, displayName: user.DisplayName);

        var result = await controller.AddComment(book.Id, new CreateCommentRequest { Text = "  Review text  " }, CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        var response = Assert.IsType<CommentResponse>(created.Value);
        Assert.Equal("Review text", response.Text);
        Assert.Equal(user.DisplayName, response.DisplayName);
        Assert.Equal("Review text", (await db.Comments.SingleAsync()).Text);
    }

    [Fact]
    public async Task DeleteComment_ReturnsNotFoundWhenCommentDoesNotExist()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new CommentsController(db);

        var result = await controller.DeleteComment(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteComment_ForbidsDifferentUser()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com");
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        var comment = new Comment { Book = book, User = owner, Text = "Review" };
        db.Comments.Add(comment);
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, userId: owner.Id + 1);

        var result = await controller.DeleteComment(comment.Id, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        Assert.Single(await db.Comments.ToListAsync());
    }

    [Fact]
    public async Task DeleteComment_AllowsOwner()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com");
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        var comment = new Comment { Book = book, User = owner, Text = "Review" };
        db.Comments.Add(comment);
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, owner.Id);

        var result = await controller.DeleteComment(comment.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.Comments.ToListAsync());
    }

    [Fact]
    public async Task DeleteComment_AllowsAdminToDeleteAnotherUsersComment()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var owner = ControllerTestSupport.CreateUser("owner@example.com");
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(owner, "Book");
        db.Books.Add(book);
        var comment = new Comment { Book = book, User = owner, Text = "Review" };
        db.Comments.Add(comment);
        await db.SaveChangesAsync();
        var controller = new CommentsController(db);
        ControllerTestSupport.SetUser(controller, userId: owner.Id + 1, role: nameof(UserRole.Admin));

        var result = await controller.DeleteComment(comment.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.Comments.ToListAsync());
    }
}
