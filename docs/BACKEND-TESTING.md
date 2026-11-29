# Backend tests

Run locally or in CI:

```bash
dotnet restore SchoolManagement.csproj
dotnet build SchoolManagement.csproj --configuration Release --no-restore
dotnet test tests/SchoolManagement.Tests/SchoolManagement.Tests.csproj --configuration Release
```

The current test project covers EF Core model-level uniqueness and delete behavior plus profile-photo validation. SQLite is used only for isolated test metadata; it is not a substitute for PostgreSQL integration testing. Authentication/controller integration tests and Supabase/PostgreSQL tests remain outstanding until isolated test configuration and credentials are provided.
