
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Models;

namespace SchoolManagement.Data
{
    public class SchoolDbContext : IdentityDbContext<ApplicationUser>
    {
        public SchoolDbContext(
            DbContextOptions options)
            : base(options)
        {
        }

        public DbSet<Student> Students { get; set; }

        public DbSet<Class> Classes { get; set; }

        public DbSet<Teacher> Teachers { get; set; }
        public DbSet<AcademicYear> AcademicYears { get; set; }
        public DbSet<SchoolSection> Sections { get; set; }
        public DbSet<Enrollment> Enrollments { get; set; }
        public DbSet<Subject> Subjects { get; set; }
        public DbSet<ClassSubject> ClassSubjects { get; set; }
        public DbSet<TeacherAssignment> TeacherAssignments { get; set; }
        public DbSet<AttendanceRecord> Attendance { get; set; }
        public DbSet<Exam> Exams { get; set; }
        public DbSet<ExamSubject> ExamSubjects { get; set; }
        public DbSet<Mark> Marks { get; set; }
        public DbSet<KnowledgeDocument> KnowledgeDocuments { get; set; }
        public DbSet<KnowledgeChunk> KnowledgeChunks { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Student>()
                .HasOne(s => s.Class)
                .WithMany(c => c.Students)
                .HasForeignKey(s => s.ClassId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AcademicYear>().HasIndex(x => x.Name).IsUnique();
            modelBuilder.Entity<SchoolSection>().HasKey(x => x.SectionId);
            modelBuilder.Entity<SchoolSection>().HasIndex(x => new { x.ClassId, x.Name }).IsUnique();
            modelBuilder.Entity<Enrollment>().HasIndex(x => new { x.StudentId, x.AcademicYearId }).IsUnique();
            modelBuilder.Entity<Enrollment>().HasIndex(x => new { x.SectionId, x.AcademicYearId, x.RollNumber }).IsUnique();
            modelBuilder.Entity<SchoolSection>().HasOne(x => x.Class).WithMany(x => x.Sections).HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Enrollment>().HasOne(x => x.Student).WithMany(x => x.Enrollments).HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Enrollment>().HasOne(x => x.Section).WithMany(x => x.Enrollments).HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Enrollment>().HasOne(x => x.AcademicYear).WithMany(x => x.Enrollments).HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Subject>().HasIndex(x => x.Code).IsUnique();
            modelBuilder.Entity<ClassSubject>().HasIndex(x => new { x.ClassId, x.SubjectId }).IsUnique();
            modelBuilder.Entity<TeacherAssignment>().HasIndex(x => new { x.TeacherId, x.ClassSubjectId, x.AcademicYearId }).IsUnique();
            modelBuilder.Entity<AttendanceRecord>().HasIndex(x => new { x.EnrollmentId, x.Date }).IsUnique();
            modelBuilder.Entity<ExamSubject>().HasIndex(x => new { x.ExamId, x.ClassSubjectId }).IsUnique();
            modelBuilder.Entity<Mark>().HasIndex(x => new { x.ExamSubjectId, x.EnrollmentId }).IsUnique();
            modelBuilder.Entity<KnowledgeChunk>().HasIndex(x => new { x.KnowledgeDocumentId, x.ChunkNumber }).IsUnique();
            modelBuilder.Entity<ClassSubject>().HasOne(x => x.Class).WithMany(x => x.ClassSubjects).HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ClassSubject>().HasOne(x => x.Subject).WithMany(x => x.ClassSubjects).HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TeacherAssignment>().HasOne(x => x.Teacher).WithMany(x => x.Assignments).HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TeacherAssignment>().HasOne(x => x.ClassSubject).WithMany(x => x.TeacherAssignments).HasForeignKey(x => x.ClassSubjectId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<TeacherAssignment>().HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<AttendanceRecord>().HasOne(x => x.Enrollment).WithMany(x => x.Attendance).HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Exam>().HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ExamSubject>().HasOne(x => x.Exam).WithMany(x => x.ExamSubjects).HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ExamSubject>().HasOne(x => x.ClassSubject).WithMany(x => x.ExamSubjects).HasForeignKey(x => x.ClassSubjectId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Mark>().HasOne(x => x.ExamSubject).WithMany(x => x.Marks).HasForeignKey(x => x.ExamSubjectId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Mark>().HasOne(x => x.Enrollment).WithMany(x => x.Marks).HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<KnowledgeChunk>().HasOne(x => x.Document).WithMany(x => x.Chunks).HasForeignKey(x => x.KnowledgeDocumentId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<Enrollment>().Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            modelBuilder.Entity<AttendanceRecord>().Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            modelBuilder.Entity<Teacher>().Property(x => x.IsActive).HasDefaultValue(true);
            modelBuilder.Entity<Student>().Property(x => x.IsActive).HasDefaultValue(true);
        }
    }
}
