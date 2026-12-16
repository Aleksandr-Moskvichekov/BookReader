using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BookReader.Data.Models;
using BookReader.Recuests.Auth;
using BookReader.Responses.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TestBookReader;

[Collection(PostgreSqlCollection.Name)]
public class HttpAuthIntegrationTests(PostgreSqlFixture postgres)
{
    [Fact]
    public async Task RegisterAndLogin_ReturnTokensAndPersistUser()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);
        var register = await scope.Client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = "http-reader@example.com",
            Password = "password123",
            DisplayName = "HTTP Reader"
        });

        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var registered = await register.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(registered);
        Assert.False(string.IsNullOrWhiteSpace(registered.Token));
        Assert.False(string.IsNullOrWhiteSpace(registered.RefreshToken));
        Assert.Equal("http-reader@example.com", registered.User.Email);
        Assert.Equal(nameof(UserRole.User), registered.User.Role);
        Assert.True(await scope.Db.Users.AnyAsync(user => user.Email == "http-reader@example.com"));

        var login = await scope.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "http-reader@example.com",
            Password = "password123"
        });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loggedIn = await login.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(loggedIn);
        scope.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loggedIn.Token);
        var me = await scope.Client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var meJson = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Assert.Equal("http-reader@example.com", meJson.RootElement.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Login_EnforcesFiveAttemptsPerMinutePerIp()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await scope.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                Email = "missing-user@example.com",
                Password = "incorrect-password"
            });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var limitedResponse = await scope.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "missing-user@example.com",
            Password = "incorrect-password"
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
    }

    [Fact]
    public async Task JwtPipeline_RejectsMissingInvalidBannedAndRevokedUsers()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);
        var reader = ControllerTestSupport.CreateUser("http-reader@example.com");
        scope.Db.Users.Add(reader);
        await scope.Db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await scope.Client.GetAsync("/api/auth/me")).StatusCode);
        scope.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await scope.Client.GetAsync("/api/auth/me")).StatusCode);

        scope.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(reader.Id, reader.TokenVersion, nameof(UserRole.User)));
        Assert.Equal(HttpStatusCode.OK, (await scope.Client.GetAsync("/api/auth/me")).StatusCode);

        reader.TokenVersion++;
        await scope.Db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await scope.Client.GetAsync("/api/auth/me")).StatusCode);

        reader.TokenVersion--;
        reader.IsBanned = true;
        await scope.Db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await scope.Client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Authorization_EnforcesAdminRoleAndApiControllerValidation()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);
        var user = ControllerTestSupport.CreateUser("http-reader@example.com");
        scope.Db.Users.Add(user);
        await scope.Db.SaveChangesAsync();
        scope.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", CreateToken(user.Id, user.TokenVersion, nameof(UserRole.User)));

        Assert.Equal(HttpStatusCode.Forbidden, (await scope.Client.GetAsync("/api/admin/users")).StatusCode);
        var invalidRegistration = await scope.Client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = "invalid",
            Password = "123",
            DisplayName = "Reader"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRegistration.StatusCode);
    }

    [Fact]
    public async Task UploadBookFile_AcceptsExactly50MiBAndRejectsOneByteMore()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);
        var author = ControllerTestSupport.CreateUser("http-author@example.com", UserRole.Author);
        scope.Db.Users.Add(author);
        await scope.Db.SaveChangesAsync();
        var book = ControllerTestSupport.CreateBook(author, "Boundary upload book");
        scope.Db.Books.Add(book);
        await scope.Db.SaveChangesAsync();
        scope.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", CreateToken(author.Id, author.TokenVersion, nameof(UserRole.Author)));

        const int maxFileSize = 50 * 1024 * 1024;
        using (var exactLimitContent = CreatePdfMultipartContent(maxFileSize))
        {
            var exactLimitResponse = await scope.Client.PostAsync(
                $"/api/books/{book.Id}/files", exactLimitContent);
            Assert.Equal(HttpStatusCode.Created, exactLimitResponse.StatusCode);
        }

        using (var oversizedContent = CreatePdfMultipartContent(maxFileSize + 1))
        {
            var oversizedResponse = await scope.Client.PostAsync(
                $"/api/books/{book.Id}/files", oversizedContent);
            Assert.True(
                oversizedResponse.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge,
                $"Expected 400 or 413 for a file over the limit, got {(int)oversizedResponse.StatusCode}.");
        }

        Assert.Equal(1, await scope.Db.BookFiles.CountAsync());
    }

    [Fact]
    public async Task Authorization_RejectsAdminRouteWithoutToken()
    {
        await using var scope = await HttpTestScope.CreateAsync(postgres.ConnectionString);

        Assert.Equal(HttpStatusCode.Unauthorized, (await scope.Client.GetAsync("/api/admin/users")).StatusCode);
    }

    private static MultipartFormDataContent CreatePdfMultipartContent(int size)
    {
        var fileContent = new byte[size];
        "%PDF-"u8.CopyTo(fileContent);
        var multipartContent = new MultipartFormDataContent();
        var filePart = new ByteArrayContent(fileContent);
        filePart.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        multipartContent.Add(filePart, "file", "boundary.pdf");
        return multipartContent;
    }

    private static string CreateToken(int userId, int tokenVersion, string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, "http-reader@example.com"),
            new Claim(ClaimTypes.Role, role),
            new Claim("token_version", tokenVersion.ToString())
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("integration-test-secret-key-at-least-32-bytes"));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = "BookReader.IntegrationTests",
            Audience = "BookReader.IntegrationTests.Client",
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = credentials
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
