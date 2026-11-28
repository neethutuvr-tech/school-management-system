using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace SchoolManagement.Data;

public sealed class PostgreSqlSchoolDbContextFactory : IDesignTimeDbContextFactory<PostgreSqlSchoolDbContext>
{
    public PostgreSqlSchoolDbContext CreateDbContext(string[] args)
    {
        // Design-time migrations do not connect to this placeholder database.
        // The real connection is injected only at runtime through secrets.
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSql")
            ?? "Host=localhost;Database=school_management;Username=postgres;Password=local-only";
        var options = new DbContextOptionsBuilder<PostgreSqlSchoolDbContext>()
            .UseNpgsql(connectionString, postgres => postgres.MigrationsAssembly(typeof(PostgreSqlSchoolDbContext).Assembly.FullName))
            .Options;
        return new PostgreSqlSchoolDbContext(options);
    }
}
