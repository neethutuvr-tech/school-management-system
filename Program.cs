using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.Services;

var builder = WebApplication.CreateBuilder(args);
var databaseProvider = builder.Configuration["Database:Provider"] ?? "SqlServer";
var usePostgreSql = databaseProvider.Equals("PostgreSql", StringComparison.OrdinalIgnoreCase)
    || databaseProvider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase);
var isRenderProduction = builder.Environment.IsProduction()
    && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RENDER_SERVICE_ID"));
string? databaseHost = null;

if (isRenderProduction && !usePostgreSql)
    throw new InvalidOperationException("Render production must select Database__Provider=PostgreSql.");

if (usePostgreSql)
{
    // Render production deliberately reads the environment variable directly.
    // This prevents a checked-in JSON value or fallback from selecting the
    // Supabase direct database endpoint.
    var connectionString = isRenderProduction
        ? Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSql")
        : builder.Configuration.GetConnectionString("PostgreSql");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Set the Render environment variable ConnectionStrings__PostgreSql.");

    var parsedPostgresConnection = new NpgsqlConnectionStringBuilder(connectionString);
    databaseHost = parsedPostgresConnection.Host;
    if (isRenderProduction &&
        (!string.Equals(databaseHost, "aws-1-ap-south-1.pooler.supabase.com", StringComparison.OrdinalIgnoreCase)
         || parsedPostgresConnection.Port != 5432))
        throw new InvalidOperationException(
            "Render production PostgreSQL must use aws-1-ap-south-1.pooler.supabase.com:5432 via ConnectionStrings__PostgreSql.");

    // Supabase's free shared session pooler is IPv4-compatible and supports the
    // persistent EF Core connection pool used by this web service.
    var postgresOptions = new NpgsqlConnectionStringBuilder(connectionString)
    {
        SslMode = isRenderProduction ? SslMode.VerifyFull : parsedPostgresConnection.SslMode,
        // Supabase password authentication uses TLS; do not probe for optional
        // Kerberos/GSS libraries that are not part of the slim ASP.NET runtime.
        // This does not weaken TLS or certificate validation.
        GssEncryptionMode = GssEncryptionMode.Disable,
        MaxPoolSize = 5,
        MinPoolSize = 0,
        Timeout = 15,
        CommandTimeout = 30,
        ApplicationName = "SchoolManagement"
    };
    var rootCertificateBase64 = builder.Configuration["SUPABASE_ROOT_CA_BASE64"];
    if (builder.Environment.IsProduction() && string.IsNullOrWhiteSpace(rootCertificateBase64))
        throw new InvalidOperationException(
            "Set SUPABASE_ROOT_CA_BASE64 to the Supabase database root CA certificate encoded as base64.");

    if (!string.IsNullOrWhiteSpace(rootCertificateBase64))
    {
        byte[] rootCertificateBytes;
        try
        {
            rootCertificateBytes = Convert.FromBase64String(rootCertificateBase64);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("SUPABASE_ROOT_CA_BASE64 is not valid base64.", ex);
        }

        var rootCertificatePath = Path.Combine(Path.GetTempPath(), "supabase-root-ca.pem");
        await File.WriteAllBytesAsync(rootCertificatePath, rootCertificateBytes);
        postgresOptions.RootCertificate = rootCertificatePath;
    }

    builder.Services.AddDbContext<PostgreSqlSchoolDbContext>(options =>
        options.UseNpgsql(postgresOptions.ConnectionString,
            postgres => postgres.MigrationsAssembly(typeof(PostgreSqlSchoolDbContext).Assembly.FullName)));
    // Identity and the existing controllers use the shared model context type.
    // Resolving it to the PostgreSQL subclass selects the PostgreSQL migration set.
    builder.Services.AddScoped<SchoolDbContext>(services => services.GetRequiredService<PostgreSqlSchoolDbContext>());
}
else
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? builder.Configuration["SCHOOL_SQL_CONNECTION_STRING"];
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection for SQL Server or Database__Provider=PostgreSql with ConnectionStrings__PostgreSql.");

    var sqlConnection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
    databaseHost = sqlConnection.DataSource;
    builder.Services.AddDbContext<SchoolDbContext>(options => options.UseSqlServer(connectionString));
}

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<SchoolDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "__Host-SchoolManagement.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Home/AccessDenied";
    options.SlidingExpiration = true;
});
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(2));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Render terminates TLS at its managed edge proxy; the service origin is not
    // directly exposed to client traffic. Clear the defaults so the edge headers
    // are accepted on Render's rotating proxy addresses.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});


var dataProtectionBuilder = builder.Services.AddDataProtection()
    .SetApplicationName("SchoolManagement");
var persistKeysToPostgres = usePostgreSql &&
    builder.Configuration.GetValue<bool>("DATA_PROTECTION_PERSIST_TO_POSTGRES");
if (persistKeysToPostgres)
{
    var certificateBase64 = builder.Configuration["DATA_PROTECTION_CERTIFICATE_PFX_BASE64"];
    var certificatePassword = builder.Configuration["DATA_PROTECTION_CERTIFICATE_PASSWORD"];
    if (string.IsNullOrWhiteSpace(certificateBase64) || string.IsNullOrWhiteSpace(certificatePassword))
        throw new InvalidOperationException(
            "PostgreSQL Data Protection requires DATA_PROTECTION_CERTIFICATE_PFX_BASE64 and DATA_PROTECTION_CERTIFICATE_PASSWORD.");

    byte[] certificateBytes;
    try { certificateBytes = Convert.FromBase64String(certificateBase64); }
    catch (FormatException ex)
    {
        throw new InvalidOperationException("DATA_PROTECTION_CERTIFICATE_PFX_BASE64 is not valid base64.", ex);
    }

    var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12(
        certificateBytes, certificatePassword,
        System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.EphemeralKeySet);
    if (!certificate.HasPrivateKey)
        throw new InvalidOperationException("The Data Protection certificate must include its private key.");

    builder.Services.AddSingleton(certificate);
    dataProtectionBuilder
        .PersistKeysToDbContext<PostgreSqlSchoolDbContext>()
        .ProtectKeysWithCertificate(certificate);
}
else
{
    var dataProtectionPath = builder.Configuration["ASPNETCORE_DATA_PROTECTION_KEYS_PATH"];
    if (!string.IsNullOrWhiteSpace(dataProtectionPath))
    {
        Directory.CreateDirectory(dataProtectionPath);
        dataProtectionBuilder.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));
    }
}
builder.Services.AddHttpClient<IEmailSender, ResendEmailSender>(client =>
    client.Timeout = TimeSpan.FromSeconds(20));

builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient<PhotoStorageService>();
builder.Services.AddScoped<StudentRegistrationService>();
builder.Services.AddHttpClient<IRagService, OpenAiRagService>(client =>
    client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("ai", context =>
    {
        var partition = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    options.AddPolicy("registration", context =>
    {
        var partition = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

var app = builder.Build();
app.Logger.LogInformation(
    "Database provider selected: {DatabaseProvider}; host: {DatabaseHost}",
    usePostgreSql ? "PostgreSQL" : "SQL Server",
    databaseHost ?? "not-configured");

using (var scope = app.Services.CreateScope())
{
    var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
    var db = scope.ServiceProvider.GetRequiredService<SchoolDbContext>();
    // Never create or migrate a remote database during application startup.
    // Keep the legacy EnsureCreated option limited to local SQL Server development.
    if (app.Environment.IsDevelopment() && !usePostgreSql
        && configuration.GetValue<bool>("Database:InitializeIfEmpty"))
        await db.Database.EnsureCreatedAsync();

    // Identity seeding writes roles and may create an administrator. PostgreSQL
    // and production databases require an explicit opt-in after schema approval.
    var initializeIdentity = (!usePostgreSql && app.Environment.IsDevelopment())
        || configuration.GetValue<bool>("Database:InitializeIdentity");
    if (initializeIdentity)
    {
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Admin", "Principal", "Teacher", "Student" })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole(role));
                if (!roleResult.Succeeded)
                {
                    app.Logger.LogError("Identity role creation failed for {RoleName}. Identity error codes: {IdentityErrorCodes}", role, GetIdentityErrorCodes(roleResult));
                    if (!await roleManager.RoleExistsAsync(role))
                        throw new InvalidOperationException($"Could not create the {role} role. Review Identity error codes in the application logs.");

                    app.Logger.LogInformation("Reusing the role created by another startup for {RoleName}.", role);
                }
            }
        }

        // Reuse the configured account on every startup. Only a missing account
        // requires a password; never log or include that password in an exception.
        var email = app.Configuration["BootstrapAdmin:Email"]?.Trim();
        var password = app.Configuration["BootstrapAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(email))
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByEmailAsync(email);
            if (admin is null)
            {
                if (string.IsNullOrWhiteSpace(password))
                {
                    app.Logger.LogError("Bootstrap admin account is missing and BootstrapAdmin:Password is not configured.");
                    throw new InvalidOperationException("The bootstrap admin account is missing and cannot be created without its configured password.");
                }

                admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                var createResult = await userManager.CreateAsync(admin, password);
                if (!createResult.Succeeded)
                {
                    var errorCodes = GetIdentityErrorCodes(createResult);
                    app.Logger.LogError("Bootstrap admin creation failed. ASP.NET Identity error codes: {IdentityErrorCodes}", errorCodes);

                    // A concurrent startup may have created the same account after
                    // our initial lookup. Reuse it only when the configured email matches.
                    admin = await userManager.FindByEmailAsync(email);
                    if (admin is null)
                        throw new InvalidOperationException("The configured bootstrap admin could not be created. Review Identity error codes in the application logs.");

                    app.Logger.LogInformation("Reusing the matching bootstrap admin account found after a create conflict.");
                }
            }
            else
                app.Logger.LogInformation("Reusing the existing bootstrap admin account.");

            if (!await userManager.IsInRoleAsync(admin, "Admin"))
            {
                var roleResult = await userManager.AddToRoleAsync(admin, "Admin");
                if (!roleResult.Succeeded)
                {
                    app.Logger.LogError("Bootstrap admin role assignment failed. ASP.NET Identity error codes: {IdentityErrorCodes}", GetIdentityErrorCodes(roleResult));
                    if (!await userManager.IsInRoleAsync(admin, "Admin"))
                        throw new InvalidOperationException("The configured bootstrap admin could not be assigned the Admin role. Review Identity error codes in the application logs.");

                    app.Logger.LogInformation("The bootstrap admin received the Admin role during a concurrent startup.");
                }
            }
        }
    }
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads") && context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
});
app.UseStaticFiles();

app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();

app.MapGet("/health/ready", CheckDatabaseHealth).AllowAnonymous();

// Render's configured healthCheckPath remains a database-readiness check.
app.MapGet("/health", CheckDatabaseHealth).AllowAnonymous();

static async Task<IResult> CheckDatabaseHealth(SchoolDbContext db, CancellationToken ct)
{
    try
    {
        // Readiness executes a real query through the same DbContext registration
        // used by Identity and the MVC controllers.
        await db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").SingleAsync(ct);
        return Results.Ok(new { status = "ready", database = "reachable" });
    }
    catch
    {
        // Keep provider details and connection failures out of the public response.
        return Results.Json(new { status = "not_ready", database = "unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

static string GetIdentityErrorCodes(IdentityResult result)
{
    var errorCodes = string.Join(", ", result.Errors
        .Select(error => error.Code)
        .Where(code => !string.IsNullOrWhiteSpace(code))
        .Distinct(StringComparer.Ordinal));

    return string.IsNullOrWhiteSpace(errorCodes) ? "Unknown" : errorCodes;
}

public partial class Program { }
