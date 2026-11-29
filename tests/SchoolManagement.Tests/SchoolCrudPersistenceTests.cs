using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class SchoolCrudPersistenceTests
{
    [Fact]
    public async Task ClassAndSubjectCanBeCreatedReadUpdatedAndDeleted()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SchoolDbContext>().UseSqlite(connection).Options;
        await using var db = new SchoolDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var schoolClass = new SchoolManagement.Models.Class { ClassName = "Grade 7", Section = "A" };
        var subject = new Subject { Code = "SCI-7", Name = "Science" };
        db.Classes.Add(schoolClass);
        db.Subjects.Add(subject);
        await db.SaveChangesAsync();

        var loadedClass = await db.Classes.SingleAsync(x => x.ClassId == schoolClass.ClassId);
        var loadedSubject = await db.Subjects.SingleAsync(x => x.SubjectId == subject.SubjectId);
        loadedClass.Section = "B";
        loadedSubject.Name = "General Science";
        await db.SaveChangesAsync();

        Assert.Equal("B", (await db.Classes.SingleAsync()).Section);
        Assert.Equal("General Science", (await db.Subjects.SingleAsync()).Name);

        db.Classes.Remove(loadedClass);
        db.Subjects.Remove(loadedSubject);
        await db.SaveChangesAsync();
        Assert.Empty(await db.Classes.ToListAsync());
        Assert.Empty(await db.Subjects.ToListAsync());
    }

    [Fact]
    public async Task DuplicateSubjectCodeIsRejectedByDatabaseUniqueIndex()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SchoolDbContext>().UseSqlite(connection).Options;
        await using var db = new SchoolDbContext(options);
        await db.Database.EnsureCreatedAsync();

        db.Subjects.Add(new Subject { Code = "MATH-1", Name = "Mathematics" });
        await db.SaveChangesAsync();
        db.Subjects.Add(new Subject { Code = "MATH-1", Name = "Mathematics duplicate" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
