using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolManagement.Data;
using SchoolManagement.Models;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class IdentityWorkflowTests
{
    private static async Task<(ServiceProvider Provider, SqliteConnection Connection)> CreateIdentityStoreAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<SchoolDbContext>(options => options.UseSqlite(connection));
        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
        }).AddEntityFrameworkStores<SchoolDbContext>().AddDefaultTokenProviders();

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SchoolDbContext>().Database.EnsureCreatedAsync();
        return (provider, connection);
    }

    [Fact]
    public async Task UserCanRegisterAndReceiveEmailConfirmationToken()
    {
        var (provider, connection) = await CreateIdentityStoreAsync();
        try
        {
            using var scope = provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "student-1", Email = "student@example.test", StudentId = 1 };
            var created = await users.CreateAsync(user, "StrongPassword!123");
            Assert.True(created.Succeeded, string.Join(",", created.Errors.Select(x => x.Code)));
            Assert.False(user.EmailConfirmed);

            var token = await users.GenerateEmailConfirmationTokenAsync(user);
            var confirmed = await users.ConfirmEmailAsync(user, token);
            Assert.True(confirmed.Succeeded);
            Assert.True(await users.IsEmailConfirmedAsync(user));
        }
        finally { await provider.DisposeAsync(); await connection.DisposeAsync(); }
    }

    [Fact]
    public async Task PasswordRecoveryTokenResetsPasswordAndInvalidatesOldPassword()
    {
        var (provider, connection) = await CreateIdentityStoreAsync();
        try
        {
            using var scope = provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "teacher-1", Email = "teacher@example.test", EmailConfirmed = true, TeacherId = 1 };
            Assert.True((await users.CreateAsync(user, "OldPassword!123")).Succeeded);

            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, "NewPassword!456");
            Assert.True(reset.Succeeded);
            Assert.False(await users.CheckPasswordAsync(user, "OldPassword!123"));
            Assert.True(await users.CheckPasswordAsync(user, "NewPassword!456"));
        }
        finally { await provider.DisposeAsync(); await connection.DisposeAsync(); }
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Teacher")]
    [InlineData("Student")]
    public async Task IdentityRoleAssignmentIsEnforcedByRoleStore(string role)
    {
        var (provider, connection) = await CreateIdentityStoreAsync();
        try
        {
            using var scope = provider.CreateScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
            var user = new ApplicationUser { UserName = role.ToLowerInvariant(), Email = $"{role.ToLowerInvariant()}@example.test" };
            Assert.True((await users.CreateAsync(user, "StrongPassword!123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            Assert.True(await users.IsInRoleAsync(user, role));
            Assert.False(await users.IsInRoleAsync(user, "Unassigned"));
        }
        finally { await provider.DisposeAsync(); await connection.DisposeAsync(); }
    }

    [Fact]
    public async Task WeakPasswordsAreRejectedByConfiguredIdentityPolicy()
    {
        var (provider, connection) = await CreateIdentityStoreAsync();
        try
        {
            using var scope = provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "weak-user", Email = "weak@example.test" };
            var result = await users.CreateAsync(user, "weak");
            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Code == "PasswordTooShort");
        }
        finally { await provider.DisposeAsync(); await connection.DisposeAsync(); }
    }
}
