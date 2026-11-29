# Backend tests

Run locally or in CI:

```bash
dotnet restore SchoolManagement.csproj
dotnet build SchoolManagement.csproj --configuration Release --no-restore
dotnet test tests/SchoolManagement.Tests/SchoolManagement.Tests.csproj --configuration Release
```

The current test project covers EF Core model-level uniqueness and delete behavior plus profile-photo validation. SQLite is used only for isolated test metadata; it is not a substitute for PostgreSQL integration testing. Authentication/controller integration tests and Supabase/PostgreSQL tests remain outstanding until isolated test configuration and credentials are provided.

## Separate disposable PostgreSQL test database

Never point tests at the Render/Supabase production connection string. Use a disposable local PostgreSQL instance (no volume) or an isolated CI PostgreSQL service. Example with Docker:

```powershell
docker run --rm --name schoolhouse-pg-test `
  -e POSTGRES_USER=schooltest `
  -e POSTGRES_PASSWORD=local-only-test-password `
  -e POSTGRES_DB=schoolhouse_test `
  -p 55432:5432 postgres:16
```

In a second terminal, set the local-only variables for the app:

```powershell
$env:Database__Provider = "PostgreSql"
$env:ConnectionStrings__PostgreSql = "Host=localhost;Port=55432;Database=schoolhouse_test;Username=schooltest;Password=local-only-test-password;SSL Mode=Disable"
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef database update --project SchoolManagement.csproj --context PostgreSqlSchoolDbContext
```

The connection string above is for a disposable local container only. Do not copy it into Render, do not use the production Supabase host, and do not use `EnsureDeleted` or database reset against any shared database. Stop the container with Ctrl+C in its first terminal; `--rm` discards the database when the container exits.

**Current verification limit:** the repository's current automated suite is primarily isolated unit/model tests. A full `WebApplicationFactory` HTTP suite covering auth, role enforcement, CRUD, marks, exams, attendance and cross-account data isolation has not yet been implemented or run. The PostgreSQL container instructions prepare a safe target, but do not imply that those end-to-end tests already exist.

## Supabase Storage test isolation

Create a separate private bucket named `school-photos-test` in a non-production Supabase project. Apply the same JPEG/PNG/WebP MIME allow-list and 4 MB maximum as the app. For a local-only test process, configure `SUPABASE_URL`, `SUPABASE_STORAGE_BUCKET=school-photos-test`, and `SUPABASE_SERVICE_ROLE_KEY` in environment variables or a local secret store. Use only generated synthetic images with non-person content. Test upload, authenticated download, rejection of anonymous/unauthorized access, invalid MIME/signature and over-limit files. Delete only the synthetic objects created by the test after assertions pass. Never point these tests at the production bucket.

**Current verification limit:** live Supabase Storage upload/download and authorization tests require the dedicated test bucket and a test service-role credential; they have not been run. Do not share the service-role key in chat or source control.

## Executable HTTP integration tests

The test project now includes a `WebApplicationFactory<Program>` fixture and HTTP-level smoke/authorization tests. They use the real MVC middleware, route mapping, authorization attributes and PostgreSQL EF Core provider. CI passes a disposable PostgreSQL 16 connection through `TEST_POSTGRES_CONNECTION` after applying the repository's PostgreSQL migrations.

The fixture fails closed unless the connection host is `localhost`, `127.0.0.1`, `::1`, or the CI service hostname `postgres`, and the database name contains `test`. It never falls back to `ConnectionStrings__PostgreSql`, Render, or Supabase configuration. The CI connection uses only the ephemeral service container.

Current HTTP coverage includes public account entry pages, rejection of missing confirmation/reset tokens, unauthenticated access to student management, the Admin/Principal versus Teacher/Student role boundary for student management, and the liveness/readiness endpoints. Role tests use a test-only authentication handler; they test the real authorization middleware but do not authenticate through ASP.NET Identity cookies.

**Not yet covered:** successful registration and email confirmation with persisted Identity users, password-reset token round trip, cookie login, role-specific permissions on every controller, complete CRUD routes for each domain, cross-account ownership boundaries, and actual Data Protection key encryption/restart recovery. The HTTP tests do not claim those workflows are verified. Supabase Storage tests remain mocked at the HTTP boundary unless a separate non-production project and bucket are configured.
