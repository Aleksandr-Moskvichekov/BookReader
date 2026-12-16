using BookReader.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TestBookReader;

internal sealed class HttpTestScope : IAsyncDisposable
{
    private readonly string _rootConnectionString;
    private readonly string _schema;

    private HttpTestScope(string rootConnectionString, string schema, HttpTestWebApplicationFactory factory)
    {
        _rootConnectionString = rootConnectionString;
        _schema = schema;
        Factory = factory;
        Client = factory.CreateClient();
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(rootConnectionString) { SearchPath = schema }.ConnectionString)
            .Options;
        Db = new ApplicationDbContext(dbOptions);
    }

    public HttpTestWebApplicationFactory Factory { get; }
    public HttpClient Client { get; }
    public ApplicationDbContext Db { get; }

    public static async Task<HttpTestScope> CreateAsync(string rootConnectionString)
    {
        var schema = $"http_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(rootConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var connectionStringBuilder = new NpgsqlConnectionStringBuilder(rootConnectionString) { SearchPath = schema };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionStringBuilder.ConnectionString)
            .Options;
        await using (var db = new ApplicationDbContext(options))
            await db.Database.EnsureCreatedAsync();

        var factory = new HttpTestWebApplicationFactory(connectionStringBuilder.ConnectionString);
        try
        {
            return new HttpTestScope(rootConnectionString, schema, factory);
        }
        catch
        {
            factory.Dispose();
            await DropSchemaAsync(rootConnectionString, schema);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Db.DisposeAsync();
        await Factory.DisposeAsync();
        await DropSchemaAsync(_rootConnectionString, _schema);
    }

    private static async Task DropSchemaAsync(string connectionString, string schema)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }
}
