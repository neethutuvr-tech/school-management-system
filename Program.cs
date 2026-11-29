using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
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

if (usePostgreSql)
{
    var connectionString = builder.Configuration.GetConnectionString("PostgreSql");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Set ConnectionStrings__PostgreSql in the hosting environment.");

    // Supabase's free shared session pooler is IPv4-compatible and supports the
    // persistent EF Core connection pool used by this web service.
    var postgresOptions = new NpgsqlConnectionStringBuilder(connectionString)
    {
        SslMode = SslMode.VerifyFull,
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

    builder.Services.AddDbContext<SchoolDbContext>(options => options.UseSqlServer(connectionString));
}

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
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

builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient<PhotoStorageService>();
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
});

var app = builder.Build();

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
                    throw new InvalidOperationException($"Could not create the {role} role: {string.Join("; ", roleResult.Errors.Select(x => x.Description))}");
            }
        }

        // Create the first administrator only when an operator supplies both values
        // through the host's secret settings. Nothing is seeded with a source password.
        var email = app.Configuration["BootstrapAdmin:Email"];
        var password = app.Configuration["BootstrapAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByEmailAsync(email);
            if (admin is null)
            {
                admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                var createResult = await userManager.CreateAsync(admin, password);
                if (!createResult.Succeeded)
                    throw new InvalidOperationException("The configured bootstrap admin could not be created. Check password requirements and logs.");
            }
            if (!await userManager.IsInRoleAsync(admin, "Admin"))
            {
                var roleResult = await userManager.AddToRoleAsync(admin, "Admin");
                if (!roleResult.Succeeded)
                    throw new InvalidOperationException("The configured bootstrap admin could not be assigned the Admin role.");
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

app.MapGet("/health", async (SchoolDbContext db, CancellationToken ct) =>
{
    try
    {
        return await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "ok" })
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
