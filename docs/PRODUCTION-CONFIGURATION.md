# Production configuration

All values below are configured in the hosting provider's secret/environment-variable settings. Never commit passwords, API keys, private certificates, or SMTP credentials.

## Supabase PostgreSQL

Existing required settings remain:
- `Database__Provider=PostgreSql`
- `ConnectionStrings__PostgreSql` (Session Pooler host/port; secret)
- `SUPABASE_ROOT_CA_BASE64` (base64-encoded Supabase root CA)

The application uses TLS certificate verification. Do not disable SSL.

## Email confirmation and password reset

The application email adapter expects:
- `EMAIL_SMTP_HOST`: SMTP server hostname
- `EMAIL_SMTP_PORT`: TLS SMTP port (commonly 587)
- `EMAIL_SMTP_USERNAME`: SMTP account username
- `EMAIL_SMTP_PASSWORD`: SMTP account password (secret)
- `EMAIL_FROM_ADDRESS`: verified sender address
- `EMAIL_FROM_NAME`: optional sender display name
- `EMAIL_SMTP_ENABLE_SSL=true`: TLS required

No email delivery is considered operational until a provider is configured and a real confirmation/reset message is successfully delivered to a controlled test mailbox. SMTP is not enabled by adding these variables alone; the account controller must expose the token endpoints and deliver messages.

## Persistent ASP.NET Data Protection keys

Configure `ASPNETCORE_DATA_PROTECTION_KEYS_PATH` to a persistent mounted directory, for example `/var/data/aspnet-dp-keys`, and mount a persistent Render disk at `/var/data`. The service must have a plan that supports persistent disks. Restrict directory permissions to the application process. Do not use an ephemeral container path for production keys. Key encryption at rest should be configured with a managed key-encryption provider before storing keys in a shared/untrusted filesystem.

## Supabase Storage profile photos

- `SUPABASE_URL`: HTTPS Supabase project URL
- `SUPABASE_STORAGE_BUCKET`: private bucket name (existing default in Render Blueprint: `school-photos`)
- `SUPABASE_SERVICE_ROLE_KEY`: secret service-role key; server-side only

The bucket must exist and the key must have the required object permissions. Never expose the service-role key to a browser. Test upload/download using a dedicated test object and remove only that test object after verification.

## Database migrations

Do not run `EnsureCreated`, database reset, or destructive migrations in production. Compare the deployed model's generated migration SQL and `__EFMigrationsHistory` with a read-only database inspection before applying reviewed migrations. Production migration application is a separately approved operation with a backup and rollback plan.

## Health endpoints

- `/health/live` reports that the ASP.NET process is running; it does not contact PostgreSQL.
- `/health/ready` runs `SELECT 1` through the configured EF Core provider and returns HTTP 503 if the database is unavailable.
- `/health` remains the Render readiness endpoint and performs the same database connectivity check.

A successful readiness response proves connectivity for a trivial query, not that every migration or CRUD workflow is correct.

## PostgreSQL migration verification

The application intentionally does not apply migrations automatically at startup. Before applying any migration, inspect `__EFMigrationsHistory` read-only and compare it with the PostgreSQL migration set under `Migrations/PostgreSql`. The current environment does not include an approved read-only Supabase SQL connection for this audit; do not infer migration status from a healthy `SELECT 1`.
