using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using SchoolManagement.Models;

namespace SchoolManagement.Data;

/// <summary>
/// PostgreSQL model variant. The original SchoolDbContext and SQL Server migration
/// stay available for the SQL Server branch; this context gets its own migration set.
/// </summary>
public sealed class PostgreSqlSchoolDbContext(DbContextOptions<PostgreSqlSchoolDbContext> options)
    : SchoolDbContext(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys", "public");

        // The legacy SQL Server entities explicitly use dbo. PostgreSQL deployments
        // keep the same table names and relationships in the standard public schema.
        modelBuilder.Entity<Class>().ToTable("Classes", "public");
        modelBuilder.Entity<Student>().ToTable("Students", "public");
        modelBuilder.Entity<Teacher>().ToTable("Teachers", "public");
        modelBuilder.Entity<Class>().HasIndex(x => new { x.ClassName, x.Section }).IsUnique();
        modelBuilder.Entity<Student>().HasIndex(x => x.AdmissionNumber).IsUnique();
        modelBuilder.Entity<Teacher>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<ApplicationUser>()
            .HasOne<Student>()
            .WithMany()
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ApplicationUser>()
            .HasOne<Teacher>()
            .WithMany()
            .HasForeignKey(x => x.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ApplicationUser>().HasIndex(x => x.StudentId).IsUnique();
        modelBuilder.Entity<ApplicationUser>().HasIndex(x => x.TeacherId).IsUnique();
    }
}
