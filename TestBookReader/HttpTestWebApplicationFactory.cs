using BookReader.Data;
using BookReader.Services;
using BookReader.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TestBookReader;

internal sealed class HttpTestWebApplicationFactory(string connectionString) : WebApplicationFactory<Program>
{
    public FakeFileStorageService FileStorage { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "integration-test-secret-key-at-least-32-bytes",
                ["Jwt:Issuer"] = "BookReader.IntegrationTests",
                ["Jwt:Audience"] = "BookReader.IntegrationTests.Client",
                ["Jwt:ExpiresMinutes"] = "60",
                ["Jwt:RefreshTokenExpiresDays"] = "30",
                ["ConnectionStrings:bookdb"] = connectionString
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connectionString));
            services.RemoveAll<IFileStorageService>();
            services.AddSingleton<IFileStorageService>(FileStorage);
        });
    }
}
