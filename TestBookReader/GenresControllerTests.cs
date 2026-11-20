using BookReader.Controllers;
using BookReader.Data.Models;
using BookReader.Requests.Genres;
using BookReader.Responses.Genres;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBookReader;

public class GenresControllerTests
{
    [Fact]
    public async Task GetGenres_ReturnsGenresInAlphabeticalOrder()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        db.Genres.AddRange(new Genre { Name = "Фэнтези" }, new Genre { Name = "Детектив" });
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.GetGenres(CancellationToken.None);

        var response = Assert.IsAssignableFrom<IReadOnlyList<GenreResponse>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(["Детектив", "Фэнтези"], response.Select(genre => genre.Name));
    }

    [Fact]
    public async Task GetGenre_ReturnsNotFoundWhenMissing()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.GetGenre(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetGenre_ReturnsRequestedGenre()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var genre = new Genre { Name = "Фантастика" };
        db.Genres.Add(genre);
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.GetGenre(genre.Id, CancellationToken.None);

        var response = Assert.IsType<GenreResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(genre.Id, response.Id);
        Assert.Equal(genre.Name, response.Name);
    }

    [Fact]
    public async Task CreateGenre_TrimsNameAndReturnsCreatedResponse()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.CreateGenre(new GenreWriteRequest { Name = "  Фантастика  " }, CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        var response = Assert.IsType<GenreResponse>(created.Value);
        Assert.Equal("Фантастика", response.Name);
        Assert.Equal(response.Id, Assert.Single(await db.Genres.ToListAsync()).Id);
    }

    [Fact]
    public async Task CreateGenre_RejectsBlankName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.CreateGenre(new GenreWriteRequest { Name = "  " }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await db.Genres.ToListAsync());
    }

    [Fact]
    public async Task CreateGenre_RejectsCaseInsensitiveDuplicate()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        db.Genres.Add(new Genre { Name = "Фантастика" });
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.CreateGenre(new GenreWriteRequest { Name = " фантастика " }, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Single(await db.Genres.ToListAsync());
    }

    [Fact]
    public async Task RenameGenre_ReturnsNotFoundWhenMissing()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.RenameGenre(404, new GenreWriteRequest { Name = "Новый" }, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task RenameGenre_RejectsBlankName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.RenameGenre(1, new GenreWriteRequest { Name = " " }, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task RenameGenre_RejectsDuplicateName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var first = new Genre { Name = "Первый" };
        var second = new Genre { Name = "Второй" };
        db.Genres.AddRange(first, second);
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.RenameGenre(first.Id, new GenreWriteRequest { Name = " ВТОРОЙ " }, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal("Первый", first.Name);
    }

    [Fact]
    public async Task RenameGenre_UpdatesName()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var genre = new Genre { Name = "Старое" };
        db.Genres.Add(genre);
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.RenameGenre(genre.Id, new GenreWriteRequest { Name = "  Новое  " }, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal("Новое", genre.Name);
    }

    [Fact]
    public async Task DeleteGenre_ReturnsNotFoundWhenMissing()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var controller = new GenresController(db);

        var result = await controller.DeleteGenre(404, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteGenre_RemovesGenre()
    {
        await using var db = ControllerTestSupport.CreateDbContext();
        var genre = new Genre { Name = "Фантастика" };
        db.Genres.Add(genre);
        await db.SaveChangesAsync();
        var controller = new GenresController(db);

        var result = await controller.DeleteGenre(genre.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Empty(await db.Genres.ToListAsync());
    }
}
