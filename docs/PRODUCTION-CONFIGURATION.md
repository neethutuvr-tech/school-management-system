# Production configuration

All values below are configured in the hosting provider's secret/environment-variable settings. Never commit passwords, API keys, private certificates, or SMTP credentials.

## Supabase PostgreSQL

Existing required settings remain:
- `Database__Provider=PostgreSql`
- `ConnectionStrings__PostgreSql` (Session Pooler host/port; secret)
- `SUPABASE_ROOT_CA_BASE64` (base64-encoded Supabase root CA)

The application uses TLS certificate verification. Do not disable SSL.

## Email confirmation and password reset (Resend)

The application sends mail through the Resend HTTPS API on port 443. Configure only in the hosting secret/environment settings:
- `RESEND_API_KEY`: Resend API key (secret; never commit or paste into source)
- `EMAIL_FROM_ADDRESS`: sender address verified in Resend
- `EMAIL_FROM_NAME`: optional sender display name (defaults to School Management)

No API key is hardcoded. The app can start without the key, but confirmation and reset delivery will fail closed with a configuration error when invoked. Verify a real confirmation and password-reset message to a controlled mailbox before enabling this workflow for users.

New student and teacher accounts carry an explicit confirmation-required flag. Existing accounts default to confirmation-not-required in the additive PostgreSQL migration, preserving existing sign-in access. The login action checks this flag; confirming a new account clears it. This is a compatibility bridge, not a bulk re-verification of legacy accounts.

## ASP.NET Data Protection keys in Supabase PostgreSQL

The PostgreSQL deployment can persist the ASP.NET key ring in the EF table `public."DataProtectionKeys"` and encrypt each key with an X.509 certificate. Enable only after the reviewed migration has been applied to the intended database:
- `DATA_PROTECTION_PERSIST_TO_POSTGRES=true`
- `DATA_PROTECTION_CERTIFICATE_PFX_BASE64`: base64-encoded PFX containing the certificate and private key (secret)
- `DATA_PROTECTION_CERTIFICATE_PASSWORD`: PFX password (secret)

Generate a dedicated certificate for this application. Store the PFX and password in a secure password manager and hosting secrets; do not commit the PFX, base64, password, or private key. Back up the certificate separately from the database: database key rows cannot be decrypted without the matching private key. Plan a controlled certificate/key-ring rotation and retain old certificates until all keys protected by them have expired. Keep `DATA_PROTECTION_PERSIST_TO_POSTGRES` false until the migration and secrets are configured. The older filesystem-path option remains available for a host with persistent storage, but Render Free has ephemeral storage and no persistent disk support.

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
