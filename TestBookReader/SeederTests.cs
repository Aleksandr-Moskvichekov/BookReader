using BookReader.Data;
using BookReader.Data.Models;
using BookReader.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace TestBookReader;

public class SeederTests
{
    [Fact]
    public async Task InitialGenreSeeder_AddsDefaultGenres()
    {
        await using var db = CreateDbContext();

        await InitialGenreSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(14, await db.Genres.CountAsync());
    }

    [Fact]
    public async Task InitialGenreSeeder_IsIdempotent()
    {
        await using var db = CreateDbContext();

        await InitialGenreSeeder.SeedAsync(db, NullLogger.Instance);
        await InitialGenreSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(14, await db.Genres.CountAsync());
    }

    [Fact]
    public async Task InitialGenreSeeder_DoesNotAddCaseInsensitiveDuplicate()
    {
        await using var db = CreateDbContext();
        db.Genres.Add(new Genre { Name = " фантастика " });
        await db.SaveChangesAsync();

        await InitialGenreSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(14, await db.Genres.CountAsync());
        Assert.Equal(1, await db.Genres.CountAsync(genre => genre.Name.Trim().ToLower() == "фантастика"));
    }

    [Fact]
    public async Task InitialAdminSeeder_CreatesNormalizedBootstrapAdmin()
    {
        await using var db = CreateDbContext();
        var configuration = CreateConfiguration("  ADMIN@example.com ", "  Initial Admin  ", "password123");

        await InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance);

        var admin = await db.Users.SingleAsync();
        Assert.Equal("admin@example.com", admin.Email);
        Assert.Equal("Initial Admin", admin.DisplayName);
        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.True(admin.IsBootstrapAdmin);
        Assert.True(BCrypt.Net.BCrypt.Verify("password123", admin.PasswordHash));
    }

    [Fact]
    public async Task InitialAdminSeeder_PromotesConfiguredExistingAdminToBootstrap()
    {
        await using var db = CreateDbContext();
        var admin = new User
        {
            Email = "admin@example.com",
            DisplayName = "Admin",
            PasswordHash = "hash",
            Role = UserRole.Admin
        };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        var configuration = CreateConfiguration("admin@example.com", "Initial Admin", "password123");

        await InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance);

        Assert.True(admin.IsBootstrapAdmin);
        Assert.Single(await db.Users.ToListAsync());
    }

    [Fact]
    public async Task InitialAdminSeeder_DoesNothingWhenConfigurationIsMissing()
    {
        await using var db = CreateDbContext();
        var configuration = new ConfigurationBuilder().Build();

        await InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance);

        Assert.Empty(await db.Users.ToListAsync());
    }

    [Theory]
    [InlineData("not-an-email", "password123")]
    [InlineData("admin@example.com", "1234567")]
    public async Task InitialAdminSeeder_RejectsInvalidConfiguration(string email, string password)
    {
        await using var db = CreateDbContext();
        var configuration = CreateConfiguration(email, "Initial Admin", password);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance));
    }

    [Fact]
    public async Task InitialAdminSeeder_RejectsEmailUsedByNonAdmin()
    {
        await using var db = CreateDbContext();
        db.Users.Add(new User
        {
            Email = "admin@example.com",
            DisplayName = "Existing User",
            PasswordHash = "hash",
            Role = UserRole.User
        });
        await db.SaveChangesAsync();
        var configuration = CreateConfiguration("admin@example.com", "Initial Admin", "password123");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance));
    }

    [Fact]
    public async Task InitialAdminSeeder_DoesNotCreateDuplicateWhenAdminAlreadyExists()
    {
        await using var db = CreateDbContext();
        db.Users.Add(new User
        {
            Email = "existing-admin@example.com",
            DisplayName = "Existing Admin",
            PasswordHash = "hash",
            Role = UserRole.Admin
        });
        await db.SaveChangesAsync();
        var configuration = CreateConfiguration("new-admin@example.com", "New Admin", "password123");

        await InitialAdminSeeder.SeedAsync(db, configuration, NullLogger.Instance);

        Assert.Single(await db.Users.ToListAsync());
    }

    private static ApplicationDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static IConfiguration CreateConfiguration(string email, string displayName, string password) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InitialAdmin:Email"] = email,
                ["InitialAdmin:DisplayName"] = displayName,
                ["InitialAdmin:Password"] = password
            })
            .Build();
}
