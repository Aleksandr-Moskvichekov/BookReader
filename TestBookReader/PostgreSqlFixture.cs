using BookReader.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace TestBookReader;

[CollectionDefinition(Name)]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL integration tests";
}

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .WithDatabase("bookreader_tests")
        .WithUsername("postgres")
        .WithPassword("bookreader_test_password")
        .Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public string ConnectionString => _container.GetConnectionString();

    public async Task<PostgreSqlDbScope> CreateDbScopeAsync()
    {
        var schema = $"test_{Guid.NewGuid():N}";
        var rootConnectionString = _container.GetConnectionString();

        await using (var connection = new NpgsqlConnection(rootConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var connectionStringBuilder = new NpgsqlConnectionStringBuilder(rootConnectionString)
        {
            SearchPath = schema
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionStringBuilder.ConnectionString)
            .Options;
        var db = new ApplicationDbContext(options);

        try
        {
            await db.Database.EnsureCreatedAsync();
            return new PostgreSqlDbScope(db, rootConnectionString, schema);
        }
        catch
        {
            await db.DisposeAsync();
            await DropSchemaAsync(rootConnectionString, schema);
            throw;
        }
    }

    private static async Task DropSchemaAsync(string connectionString, string schema)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }
}

public sealed class PostgreSqlDbScope : IAsyncDisposable
{
    private readonly string _rootConnectionString;
    private readonly string _schema;

    internal PostgreSqlDbScope(ApplicationDbContext db, string rootConnectionString, string schema)
    {
        Db = db;
        _rootConnectionString = rootConnectionString;
        _schema = schema;
    }

    public ApplicationDbContext Db { get; }

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync();
        await using var connection = new NpgsqlConnection(_rootConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }
}
