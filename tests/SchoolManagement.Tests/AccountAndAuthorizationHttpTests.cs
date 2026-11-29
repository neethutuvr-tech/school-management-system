using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace SchoolManagement.Tests.Integration;

/// <summary>
/// HTTP smoke/authorization tests against the real MVC pipeline and the disposable
/// PostgreSQL schema prepared by backend-ci.yml. This fixture refuses remote hosts
/// and databases whose names do not clearly identify them as test databases.
/// </summary>
public sealed class PostgreSqlWebApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly string ConnectionString = RequireDisposableConnection();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSql",
                ["ConnectionStrings:PostgreSql"] = ConnectionString,
                ["DATA_PROTECTION_PERSIST_TO_POSTGRES"] = "false"
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = IntegrationTestAuthHandler.Scheme;
                options.DefaultChallengeScheme = IntegrationTestAuthHandler.Scheme;
                options.DefaultForbidScheme = IntegrationTestAuthHandler.Scheme;
            }).AddScheme<AuthenticationSchemeOptions, IntegrationTestAuthHandler>(
                IntegrationTestAuthHandler.Scheme, _ => { });
        });
    }

    private static string RequireDisposableConnection()
    {
        var value = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException(
                "TEST_POSTGRES_CONNECTION is required. Integration tests never fall back to application or production connection strings.");

        var parsed = new Npgsql.NpgsqlConnectionStringBuilder(value);
        var hostAllowed = parsed.Host is "localhost" or "127.0.0.1" or "::1" or "postgres";
        if (!hostAllowed || !parsed.Database.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Refusing integration-test database: host must be local/CI PostgreSQL and database name must contain 'test'.");
        return value;
    }
}

public sealed class IntegrationTestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "SchoolIntegrationTest";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-Test-Role"].ToString();
        if (string.IsNullOrWhiteSpace(role))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (role is not ("Admin" or "Teacher" or "Student" or "Principal"))
            return Task.FromResult(AuthenticateResult.Fail("Unsupported test role."));

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, $"integration-{role.ToLowerInvariant()}"),
            new Claim(ClaimTypes.Name, $"integration-{role.ToLowerInvariant()}@example.test"),
            new Claim(ClaimTypes.Email, $"integration-{role.ToLowerInvariant()}@example.test"),
            new Claim(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, Scheme);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme)));
    }
}

public sealed class AccountAndAuthorizationHttpTests(PostgreSqlWebApplicationFactory factory)
    : IClassFixture<PostgreSqlWebApplicationFactory>
{
    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/Account/ForgotPassword")]
    public async Task AccountEntryPagesAreServedByMvcPipeline(string path)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        var response = await client.GetAsync(path);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task EmailConfirmationAndPasswordResetRejectMissingTokens()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest,
            (await client.GetAsync("/Account/ConfirmEmail")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest,
            (await client.GetAsync("/Account/ResetPassword")).StatusCode);
    }

    [Fact]
    public async Task ProtectedStudentManagementRequiresAuthentication()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        var response = await client.GetAsync("/Students/Index");
        Assert.True(response.StatusCode is System.Net.HttpStatusCode.Redirect
            or System.Net.HttpStatusCode.Unauthorized,
            $"Expected an authentication challenge, got {(int)response.StatusCode}.");
    }

    [Theory]
    [InlineData("Admin", System.Net.HttpStatusCode.OK)]
    [InlineData("Principal", System.Net.HttpStatusCode.OK)]
    [InlineData("Teacher", System.Net.HttpStatusCode.Forbidden)]
    [InlineData("Student", System.Net.HttpStatusCode.Forbidden)]
    public async Task StudentManagementEnforcesAdministrativeRoles(
        string role, System.Net.HttpStatusCode expected)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        var response = await client.GetAsync("/Students/Index");
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task LivenessAndReadinessUseRealHttpEndpoints()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        var live = await client.GetAsync("/health/live");
        Assert.Equal(System.Net.HttpStatusCode.OK, live.StatusCode);
        Assert.Contains("alive", await live.Content.ReadAsStringAsync());

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(System.Net.HttpStatusCode.OK, ready.StatusCode);
        Assert.Contains("reachable", await ready.Content.ReadAsStringAsync());
        Assert.Equal(System.Net.HttpStatusCode.OK,
            (await client.GetAsync("/health")).StatusCode);
    }
}
