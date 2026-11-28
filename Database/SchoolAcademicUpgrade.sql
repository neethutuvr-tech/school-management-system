/*
  SchoolManagement additive academic upgrade for SQL Server.
  Run against the existing school database after taking a normal database backup.
  This script preserves Students, Teachers, Classes, Identity accounts and records.
  Existing class/student rows are not rewritten. Run the app after this script,
  create an academic year, then use Academic records > Enroll legacy roster.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.Students', N'U') IS NULL OR OBJECT_ID(N'dbo.Classes', N'U') IS NULL OR OBJECT_ID(N'dbo.Teachers', N'U') IS NULL
    THROW 51000, 'Expected existing dbo.Students, dbo.Classes and dbo.Teachers tables were not found. No upgrade was applied.', 1;

IF EXISTS (SELECT 1 FROM dbo.Students GROUP BY AdmissionNumber HAVING COUNT(*) > 1)
    THROW 51001, 'Duplicate student admission numbers exist. Resolve duplicates before applying the academic upgrade.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.Students', N'IsActive') IS NULL
        ALTER TABLE dbo.Students ADD IsActive bit NOT NULL CONSTRAINT DF_Students_IsActive_AcademicUpgrade DEFAULT (1) WITH VALUES;
    IF COL_LENGTH(N'dbo.Teachers', N'IsActive') IS NULL
        ALTER TABLE dbo.Teachers ADD IsActive bit NOT NULL CONSTRAINT DF_Teachers_IsActive_AcademicUpgrade DEFAULT (1) WITH VALUES;

    IF OBJECT_ID(N'dbo.AcademicYears', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.AcademicYears (
            AcademicYearId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_AcademicYears PRIMARY KEY,
            Name nvarchar(32) NOT NULL,
            StartsOn date NOT NULL,
            EndsOn date NOT NULL,
            IsActive bit NOT NULL
        );
        CREATE UNIQUE INDEX IX_AcademicYears_Name ON dbo.AcademicYears(Name);
    END;

    IF OBJECT_ID(N'dbo.Sections', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Sections (
            SectionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Sections PRIMARY KEY,
            ClassId int NOT NULL,
            Name nvarchar(30) NOT NULL,
            IsActive bit NOT NULL CONSTRAINT DF_Sections_IsActive DEFAULT (1),
            CONSTRAINT FK_Sections_Classes_ClassId FOREIGN KEY (ClassId) REFERENCES dbo.Classes(ClassId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_Sections_ClassId_Name ON dbo.Sections(ClassId, Name);
    END;

    IF OBJECT_ID(N'dbo.Enrollments', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Enrollments (
            EnrollmentId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Enrollments PRIMARY KEY,
            StudentId int NOT NULL,
            SectionId int NOT NULL,
            AcademicYearId int NOT NULL,
            RollNumber nvarchar(20) NOT NULL,
            EnrolledOn date NOT NULL CONSTRAINT DF_Enrollments_EnrolledOn DEFAULT (CONVERT(date, GETUTCDATE())),
            Status nvarchar(16) NOT NULL CONSTRAINT DF_Enrollments_Status DEFAULT (N'Active'),
            CONSTRAINT FK_Enrollments_Students_StudentId FOREIGN KEY (StudentId) REFERENCES dbo.Students(StudentId) ON DELETE NO ACTION,
            CONSTRAINT FK_Enrollments_Sections_SectionId FOREIGN KEY (SectionId) REFERENCES dbo.Sections(SectionId) ON DELETE NO ACTION,
            CONSTRAINT FK_Enrollments_AcademicYears_AcademicYearId FOREIGN KEY (AcademicYearId) REFERENCES dbo.AcademicYears(AcademicYearId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_Enrollments_StudentId_AcademicYearId ON dbo.Enrollments(StudentId, AcademicYearId);
        CREATE UNIQUE INDEX IX_Enrollments_SectionId_AcademicYearId_RollNumber ON dbo.Enrollments(SectionId, AcademicYearId, RollNumber);
    END;

    IF OBJECT_ID(N'dbo.Subjects', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Subjects (
            SubjectId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Subjects PRIMARY KEY,
            Code nvarchar(20) NOT NULL,
            Name nvarchar(100) NOT NULL,
            IsActive bit NOT NULL CONSTRAINT DF_Subjects_IsActive DEFAULT (1)
        );
        CREATE UNIQUE INDEX IX_Subjects_Code ON dbo.Subjects(Code);
    END;

    IF OBJECT_ID(N'dbo.ClassSubjects', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.ClassSubjects (
            ClassSubjectId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ClassSubjects PRIMARY KEY,
            ClassId int NOT NULL,
            SubjectId int NOT NULL,
            CONSTRAINT FK_ClassSubjects_Classes_ClassId FOREIGN KEY (ClassId) REFERENCES dbo.Classes(ClassId) ON DELETE NO ACTION,
            CONSTRAINT FK_ClassSubjects_Subjects_SubjectId FOREIGN KEY (SubjectId) REFERENCES dbo.Subjects(SubjectId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_ClassSubjects_ClassId_SubjectId ON dbo.ClassSubjects(ClassId, SubjectId);
    END;

    IF OBJECT_ID(N'dbo.TeacherAssignments', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.TeacherAssignments (
            TeacherAssignmentId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TeacherAssignments PRIMARY KEY,
            TeacherId int NOT NULL,
            ClassSubjectId int NOT NULL,
            AcademicYearId int NOT NULL,
            CONSTRAINT FK_TeacherAssignments_Teachers_TeacherId FOREIGN KEY (TeacherId) REFERENCES dbo.Teachers(TeacherId) ON DELETE NO ACTION,
            CONSTRAINT FK_TeacherAssignments_ClassSubjects_ClassSubjectId FOREIGN KEY (ClassSubjectId) REFERENCES dbo.ClassSubjects(ClassSubjectId) ON DELETE NO ACTION,
            CONSTRAINT FK_TeacherAssignments_AcademicYears_AcademicYearId FOREIGN KEY (AcademicYearId) REFERENCES dbo.AcademicYears(AcademicYearId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_TeacherAssignments_TeacherId_ClassSubjectId_AcademicYearId ON dbo.TeacherAssignments(TeacherId, ClassSubjectId, AcademicYearId);
    END;

    IF OBJECT_ID(N'dbo.Attendance', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Attendance (
            AttendanceRecordId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Attendance PRIMARY KEY,
            EnrollmentId int NOT NULL,
            Date date NOT NULL,
            Status nvarchar(16) NOT NULL,
            Note nvarchar(240) NULL,
            MarkedByUserId nvarchar(450) NULL,
            CONSTRAINT FK_Attendance_Enrollments_EnrollmentId FOREIGN KEY (EnrollmentId) REFERENCES dbo.Enrollments(EnrollmentId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_Attendance_EnrollmentId_Date ON dbo.Attendance(EnrollmentId, Date);
    END;

    IF OBJECT_ID(N'dbo.Exams', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Exams (
            ExamId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Exams PRIMARY KEY,
            Name nvarchar(100) NOT NULL,
            AcademicYearId int NOT NULL,
            ExamDate date NOT NULL,
            CONSTRAINT FK_Exams_AcademicYears_AcademicYearId FOREIGN KEY (AcademicYearId) REFERENCES dbo.AcademicYears(AcademicYearId) ON DELETE NO ACTION
        );
    END;

    IF OBJECT_ID(N'dbo.ExamSubjects', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.ExamSubjects (
            ExamSubjectId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExamSubjects PRIMARY KEY,
            ExamId int NOT NULL,
            ClassSubjectId int NOT NULL,
            MaximumMarks decimal(18,2) NOT NULL,
            PassMarks decimal(18,2) NOT NULL,
            CONSTRAINT FK_ExamSubjects_Exams_ExamId FOREIGN KEY (ExamId) REFERENCES dbo.Exams(ExamId) ON DELETE NO ACTION,
            CONSTRAINT FK_ExamSubjects_ClassSubjects_ClassSubjectId FOREIGN KEY (ClassSubjectId) REFERENCES dbo.ClassSubjects(ClassSubjectId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_ExamSubjects_ExamId_ClassSubjectId ON dbo.ExamSubjects(ExamId, ClassSubjectId);
    END;

    IF OBJECT_ID(N'dbo.Marks', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Marks (
            MarkId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Marks PRIMARY KEY,
            ExamSubjectId int NOT NULL,
            EnrollmentId int NOT NULL,
            MarksObtained decimal(18,2) NOT NULL,
            UpdatedAtUtc datetime2 NOT NULL,
            EnteredByUserId nvarchar(450) NULL,
            CONSTRAINT FK_Marks_ExamSubjects_ExamSubjectId FOREIGN KEY (ExamSubjectId) REFERENCES dbo.ExamSubjects(ExamSubjectId) ON DELETE NO ACTION,
            CONSTRAINT FK_Marks_Enrollments_EnrollmentId FOREIGN KEY (EnrollmentId) REFERENCES dbo.Enrollments(EnrollmentId) ON DELETE NO ACTION
        );
        CREATE UNIQUE INDEX IX_Marks_ExamSubjectId_EnrollmentId ON dbo.Marks(ExamSubjectId, EnrollmentId);
    END;

    IF OBJECT_ID(N'dbo.KnowledgeDocuments', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.KnowledgeDocuments (
            KnowledgeDocumentId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_KnowledgeDocuments PRIMARY KEY,
            Title nvarchar(180) NOT NULL,
            FileName nvarchar(180) NOT NULL,
            UploadedAtUtc datetime2 NOT NULL,
            ChunkCount int NOT NULL
        );
    END;

    IF OBJECT_ID(N'dbo.KnowledgeChunks', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.KnowledgeChunks (
            KnowledgeChunkId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_KnowledgeChunks PRIMARY KEY,
            KnowledgeDocumentId int NOT NULL,
            ChunkNumber int NOT NULL,
            Content nvarchar(max) NOT NULL,
            EmbeddingJson nvarchar(max) NULL,
            CONSTRAINT FK_KnowledgeChunks_KnowledgeDocuments_DocumentId FOREIGN KEY (KnowledgeDocumentId) REFERENCES dbo.KnowledgeDocuments(KnowledgeDocumentId) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IX_KnowledgeChunks_KnowledgeDocumentId_ChunkNumber ON dbo.KnowledgeChunks(KnowledgeDocumentId, ChunkNumber);
    END;

    COMMIT TRANSACTION;
    PRINT 'SchoolManagement academic upgrade completed. Existing student, teacher, class and Identity rows were preserved.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
