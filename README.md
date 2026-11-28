# Schoolhouse · School Management

Schoolhouse is an ASP.NET Core MVC school operations app built with C#, ASP.NET Identity, Entity Framework Core and Microsoft SQL Server. It keeps year-based academic history for student enrollments, attendance and assessment results, and provides role-aware portals for administrators, teachers and students.

## Included workflows

- Admin/Principal management for students, teachers, classes, academic years, sections, enrollments, subjects, attendance, exams and marks.
- Archive/restore behavior for students and deactivation for teachers and subjects so historical records remain available.
- Teacher and student sign-in accounts with role checks, password policy, lockout and security-stamp invalidation.
- Unique constraints and restricted foreign keys for academic records, plus validation for marks and duplicate enrollment/attendance records.
- Responsive dashboard, navigation, data tables, forms, status indicators and student/teacher profile photos.
- AI knowledge desk for policy retrieval and cited answers through optional Groq chat completions. Local lexical retrieval works without an API key; this deployment branch makes no paid OpenAI calls.

## Local setup

Requirements: .NET 10 SDK, SQL Server and Visual Studio 2026 or later.

### Existing SchoolManagement database

1. Copy `appsettings.example.json` to `appsettings.json` and set `ConnectionStrings:DefaultConnection` in local config or User Secrets. Never commit real connection strings.
2. Back up the database. Run `Database/SchoolAcademicUpgrade.sql` against the existing database. The script is additive and checks for duplicate admission numbers before changing the schema.
3. Apply the Identity migration from Visual Studio's Package Manager Console with `Update-Database`, or use the EF Core CLI `dotnet ef database update` if that tool is installed.
4. Start the app, create an academic year, and use **Academics → Enroll legacy roster** to add current-year enrollments from existing student/class links.
5. In **Teaching**, add subjects, map them to classes and assign teachers. Then set up Attendance and Exams & Results.

The app does not overwrite or automatically migrate a non-empty database. Review the SQL upgrade script and keep a backup before applying it.

### New, empty SQL Server database

Set `Database:InitializeIfEmpty` to `true` for the first run. The app uses EF Core `EnsureCreated` to create the current complete model when the database has no tables, then seeds the four roles. It leaves a non-empty database untouched. Use this only for a new, empty database; `EnsureCreated` databases do not have EF migration history and should not later be upgraded with `Update-Database` without first adopting a migration baseline.

Set an initial administrator using `BootstrapAdmin__Email` and `BootstrapAdmin__Password` in a local secret store or deployment environment. Passwords must be at least 12 characters and include an upper-case letter, lower-case letter, digit and symbol. Omit these values after the initial admin exists. Do not use public signup for staff administration; admins create teacher and student accounts from their records.

## AI configuration

Set `GROQ_API_KEY` in the environment or .NET User Secrets to enable Groq-generated responses. Defaults are:

- API base URL: `https://api.groq.com/openai/v1`
- Chat model: `openai/gpt-oss-20b`

Optional settings: `Groq__BaseUrl`, `Groq__ChatModel`. The PostgreSQL deployment branch uses Groq only when `GROQ_API_KEY` is supplied, applies an AI request rate limit, and uses local lexical retrieval without an API key. OpenAI chat and embedding calls are disabled on that branch to avoid paid usage.

Admin and Principal users can index `.txt`, `.md` and `.csv` files up to 550 KB. The app stores chunks and optional embeddings in SQL Server. Retrieved text is treated as untrusted context. Upload approved policies only, never student personal data. LLM answers are advisory and should be reviewed by staff. Provider usage may incur separate charges; the application limits answer size and does not store API keys in the database.

## Container setup

The image listens on port 8080 and runs as a non-root user. Build locally:

```powershell
docker build -t schoolhouse:local .
```

For local Docker use, copy `.env.example` to `.env`, set a SQL Server connection string, and run:

```powershell
docker compose up --build -d
```

The named `schoolhouse_uploads` volume persists profile photos. The container prepares that directory with write access for its non-root application user. Do not expose SQL Server port 1433 to the whole Internet; allow database ingress only from the application host's security group. Use TLS at a reverse proxy or hosting load balancer before handling real school accounts or records.

The GitHub Actions workflow builds and publishes `ghcr.io/neethutuvr-tech/school-management-system` on pushes to `main`, version tags, or manual workflow runs. The published image contains application files only; it excludes local config, database files and uploads. Hosting must supply `ConnectionStrings__DefaultConnection`, an initial admin secret for the first boot, and optional `GROQ_API_KEY` through secret settings.

## Free PostgreSQL deployment branch

The separate `deployment/postgresql-free` branch adds an Npgsql EF Core 10 context and fresh PostgreSQL migrations, private Supabase Storage for profile photos, Render Docker configuration and `/health`. It keeps the SQL Server setup and SQL Server migrations on `main`. See [DEPLOYMENT_RENDER_SUPABASE.md](DEPLOYMENT_RENDER_SUPABASE.md) for provider limits, required secrets, deployment steps and backup instructions. This free configuration is for synthetic demonstration data, not production school records.

## Main routes

- `/Dashboard/Admin`, `/Dashboard/Teacher`, `/Dashboard/Student`
- `/Students`, `/Teachers`, `/Classes`
- `/Academic`, `/Attendance`, `/Assessments`, `/Subjects`
- `/AiDesk`
- `/api/ai/status`, `/api/ai/documents`, `/api/ai/ask`

Administrative pages require Admin or Principal. Attendance/results and the AI desk are role-restricted. Student and teacher photos under `/uploads` require an authenticated account.
