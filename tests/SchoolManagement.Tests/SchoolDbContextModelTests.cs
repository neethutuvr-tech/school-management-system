using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using Xunit;

namespace SchoolManagement.Tests;

public sealed class SchoolDbContextModelTests
{
    private static SchoolDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<SchoolDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        return new SchoolDbContext(options);
    }

    [Fact]
    public void AcademicAndRosterConstraintsAreUnique()
    {
        using var db = CreateContext();
        AssertUniqueIndex<AcademicYear>(db, nameof(AcademicYear.Name));
        AssertUniqueIndex<SchoolSection>(db, nameof(SchoolSection.ClassId), nameof(SchoolSection.Name));
        AssertUniqueIndex<Enrollment>(db, nameof(Enrollment.StudentId), nameof(Enrollment.AcademicYearId));
        AssertUniqueIndex<Enrollment>(db, nameof(Enrollment.SectionId), nameof(Enrollment.AcademicYearId), nameof(Enrollment.RollNumber));
    }

    [Fact]
    public void MarksAttendanceAndTeacherAssignmentsHaveDuplicateProtection()
    {
        using var db = CreateContext();
        AssertUniqueIndex<AttendanceRecord>(db, nameof(AttendanceRecord.EnrollmentId), nameof(AttendanceRecord.Date));
        AssertUniqueIndex<Mark>(db, nameof(Mark.ExamSubjectId), nameof(Mark.EnrollmentId));
        AssertUniqueIndex<TeacherAssignment>(db, nameof(TeacherAssignment.TeacherId), nameof(TeacherAssignment.ClassSubjectId), nameof(TeacherAssignment.AcademicYearId));
        AssertUniqueIndex<ExamSubject>(db, nameof(ExamSubject.ExamId), nameof(ExamSubject.ClassSubjectId));
    }

    [Fact]
    public void CoreRelationshipsUseRestrictDeleteToProtectSchoolRecords()
    {
        using var db = CreateContext();
        AssertRestrict<Enrollment>(db, nameof(Enrollment.StudentId));
        AssertRestrict<Enrollment>(db, nameof(Enrollment.SectionId));
        AssertRestrict<Enrollment>(db, nameof(Enrollment.AcademicYearId));
        AssertRestrict<Mark>(db, nameof(Mark.EnrollmentId));
        AssertRestrict<AttendanceRecord>(db, nameof(AttendanceRecord.EnrollmentId));
    }

    private static void AssertUniqueIndex<TEntity>(SchoolDbContext db, params string[] properties) where TEntity : class
    {
        var indexes = db.Model.FindEntityType(typeof(TEntity))!.GetIndexes();
        Assert.Contains(indexes, index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(properties));
    }

    private static void AssertRestrict<TEntity>(SchoolDbContext db, string foreignKeyProperty) where TEntity : class
    {
        var entity = db.Model.FindEntityType(typeof(TEntity))!;
        Assert.Contains(entity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Any(property => property.Name == foreignKeyProperty) &&
            foreignKey.DeleteBehavior == DeleteBehavior.Restrict);
    }
}