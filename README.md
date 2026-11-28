# Schoolhouse · School Management

An ASP.NET Core MVC and SQL Server school operations app using ASP.NET Identity. The academic records follow a year-based structure:

- Academic years own student enrollments.
- Enrollments connect students to sections and preserve attendance and marks across years.
- Classes map to sections and subjects; teachers receive year-specific subject assignments.
- Attendance is unique per enrollment and date, and can be corrected in place.
- Exams map to class subjects; marks are checked against the paper maximum and can be corrected.
- Student records are archived, and teacher or subject deactivation keeps historical records.
- Teacher and student profile photos are validated as JPG, PNG or WebP, size-limited, randomly named and stored outside source control.
- The AI knowledge desk indexes school-policy documents, retrieves matching passages and can answer through an OpenAI-compatible chat and embedding API.

## Local setup

Requirements: .NET 10 SDK, SQL Server, and Visual Studio 2026 or later.

1. Copy `appsettings.example.json` to `appsettings.json` and set `ConnectionStrings:DefaultConnection` for your SQL Server database. Keep local connection details in local config.
2. Run `Database/SchoolAcademicUpgrade.sql` against the existing SchoolManagement database. The script adds academic tables and status columns, preserves existing rows, and stops if it finds duplicate student admission numbers.
3. Start the app from Visual Studio or run `dotnet run`.
4. In **Academics**, create the academic year and use **Enroll legacy roster** once to create current-year enrollments from existing student/class links.
5. In **Teaching**, add subjects, map them to classes and assign teachers. Then use Attendance and Exams & Results.

Administrator accounts are not created with source-code credentials. For a fresh database, set both `BootstrapAdmin__Email` and `BootstrapAdmin__Password` in a local secret store or deployment environment. Passwords must be at least 12 characters and include an upper-case letter, lower-case letter, digit and symbol. Omit these settings after the first administrator exists.

## AI configuration

The AI knowledge desk is available without a key in passage-search mode. To enable generated answers, set `OPENAI_API_KEY` in the environment or .NET user secrets. Optional settings are:

- `OpenAI__BaseUrl` (defaults to `https://api.openai.com/v1`)
- `OpenAI__ChatModel` (defaults to `gpt-4o-mini`)
- `OpenAI__EmbeddingModel` (defaults to `text-embedding-3-small`)

Admin and Principal users can index `.txt`, `.md` and `.csv` files up to 550 KB. The app stores chunks and embeddings in SQL Server. Prompts and retrieved policy passages are sent to the configured LLM provider when a key is set. Use approved school policies and procedures only; do not upload student personal information. Results and performance summaries are descriptive and need staff review.

## Container build and publishing

Build locally from the project directory:

```powershell
docker build -t schoolhouse:local .
```

For a local container, copy `.env.example` to `.env`, set a SQL-auth connection string for a SQL Server reachable from Docker, and then run:

```powershell
docker compose up --build -d
```

The image listens on port 8080. Profile uploads use a named persistent volume. Run the SQL upgrade script against the target database before starting the app. For a public host, configure a managed SQL Server connection and a valid TLS certificate; do not expose a developer workstation's SQL Server to the Internet.

The GitHub Actions workflow builds and publishes `ghcr.io/<owner>/<repository>` when code is pushed to `main`, a version tag is created, or the workflow is manually started. The image excludes local config, databases and uploaded photos. Supply the SQL Server connection, `BootstrapAdmin__Email`, `BootstrapAdmin__Password`, and optional `OPENAI_API_KEY` through the hosting provider's secret settings.

The workflow publishes a container image. A public application host and its SQL Server connection still need to be configured before the site is reachable outside the local network.

## Important routes

- `/Dashboard/Admin`
- `/Students`, `/Teachers`, `/Classes`
- `/Academic`, `/Attendance`, `/Assessments`, `/Subjects`
- `/AiDesk`
- `/api/ai/status`, `/api/ai/documents`, `/api/ai/ask`

Administrative pages require Admin or Principal. Teacher sign-ins are created by an Admin from the teacher record. Configure assignment and teacher access policies before using the site with production staff.
