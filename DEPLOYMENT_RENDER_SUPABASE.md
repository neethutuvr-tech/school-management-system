# Render + Supabase free deployment

This guide is for the separate `deployment/postgresql-free` branch. It uses a Render Free Docker web service, a Supabase Free PostgreSQL project, and a private Supabase Storage bucket. The app receives a public Render `onrender.com` URL with managed HTTPS. Keep all data synthetic; do not enter real student records or photos in a public demo.

## Free-plan limits and behavior

Plan details checked against provider documentation on November 28, 2026:

- **Render Free web service:** 512 MB RAM, 0.1 CPU and up to 750 free instance-hours per workspace per calendar month. It sleeps after 15 minutes without inbound requests and takes about a minute to wake. Free instances have ephemeral local storage; the app must use Supabase for data and photos. The Hobby workspace includes 5 GB of outbound bandwidth and 500 build-pipeline minutes per month. Traffic to Supabase also counts as outbound traffic. If there is no payment method on file, Render suspends services or stops new builds when included limits are exhausted; if a payment method is added, overages can be billed. Keep the account on Free and do not add a payment method.
- **Supabase Free:** up to two active projects, 500 MB database size per project, 1 GB file storage, 5 GB egress and 5 GB cached egress. Maximum file upload size is 50 MB; this app limits profile photos to 4 MB. Free projects with low database activity can pause after about seven days. A paused project's data can be restored for up to one year. Free projects do not include automatic database backups. Free usage limits do not automatically bill overages, but persistent overuse can restrict the project.
- **Reliability:** Render may restart a Free instance; Supabase may pause an inactive project. There is no uptime SLA. This is a hobby/demo setup, not a dependable production ERP. Provider limits and policies can change.
- **Budget:** ₹0/month while both accounts remain on their Free plans, usage stays within the stated quotas, and no paid AI key, add-on, domain, or paid upgrade is selected. No provider can guarantee a free quota indefinitely.
- **Database network path:** Render Free and Supabase do not share a private network. The app must reach Supabase's managed shared session-pooler endpoint over the Internet using TLS and a database password. Render's default egress ranges are shared by services in the same region, not unique to this app. Supabase can apply database IP restrictions, but allowlisting Render's shared ranges is not equivalent to a private connection. If the database must have no Internet-reachable endpoint, this zero-cost architecture does not meet that requirement.

Official references: [Render free deployment limits](https://render.com/docs/free), [Render compute plans](https://render.com/docs/compute-plans), [Render bandwidth limits](https://render.com/docs/outbound-bandwidth), [Render outbound IP ranges](https://render.com/docs/outbound-ip-addresses), [Supabase pricing](https://supabase.com/pricing), [Supabase free project pausing](https://supabase.com/docs/guides/platform/free-project-pausing), [Supabase free-plan cost controls](https://supabase.com/docs/guides/platform/cost-control), [Supabase connection modes](https://supabase.com/docs/guides/database/connecting-to-postgres), [Supabase network restrictions](https://supabase.com/docs/guides/platform/network-restrictions).

## Provider setup after approval

1. Create a Supabase **Free** project in Singapore. Do not enter billing details, select a paid plan, or add an add-on. Create a **private** Storage bucket named `school-photos`; restrict accepted MIME types to JPEG, PNG and WebP and set the bucket's file-size limit to 4 MB.
2. In Supabase **Connect**, copy the **Session pooler** connection string (IPv4, port 5432). Do not use the direct endpoint from an IPv4-only host or transaction pooler mode for EF migrations. Set `sslmode=verify-full`; use the Supabase root certificate if the project certificate is not trusted by the container. The app caps its connection pool at five.
3. Copy the project URL and the server-side `service_role` key into Render secrets. The private bucket is accessed only by the server. Never put that key in browser code, a public repository, logs, or a client-side configuration file.
4. Create the Render service from `render.yaml` and select the **Free** instance. The blueprint uses the `deployment/postgresql-free` branch, Singapore region, Dockerfile and `/health` path. `autoDeployTrigger: off` keeps future commits from deploying automatically.
5. Provide the database connection string, Supabase URL, service-role key, bootstrap admin email, and a newly generated strong bootstrap password in Render's secret prompts. If needed, provide the Supabase root CA as base64 in `SUPABASE_ROOT_CA_BASE64`. Do not paste any of these values into GitHub or this document.
6. Wait for the first deployment. On startup, the app applies only migrations tagged for `PostgreSqlSchoolDbContext`, then idempotently creates the Admin, Principal, Teacher and Student roles and the bootstrap admin. After confirming admin sign-in, remove `BootstrapAdmin__Password` from Render's environment; keep the admin account itself.
7. Sign in as Admin and use the existing forms to add synthetic classes, teachers, students, an academic year, sections, enrollments, subjects, assignments, attendance, exams and marks. Create teacher/student login credentials from the management screens. Use synthetic names and images only.

The PostgreSQL migration set creates the complete current EF model in `public`, including ASP.NET Identity tables, the legacy class/student/teacher tables, academic-year and section records, enrollments, subject mappings, teacher assignments, attendance, exams, marks and the AI knowledge tables. It maps `DateOnly` to PostgreSQL `date`, UTC timestamps to `timestamp with time zone`, and enum statuses to bounded text. It adds explicit keys for sections, restrictive academic foreign keys, unique academic indexes, and foreign keys from Identity accounts to their student/teacher profiles. The SQL Server migration set remains separate and is not applied to PostgreSQL.

## Files and AI security

Student and teacher photo uploads accept JPG/JPEG, PNG and WebP up to 4 MB and verify file signatures. The database stores only an opaque object route. The object itself remains in the private Supabase bucket; the app requires Admin/Principal authorization and confirms a matching database record before reading it. Render's filesystem is not used for persistent uploads.

AI is optional. Without `GROQ_API_KEY`, the knowledge desk continues to search locally and show citations. OpenAI chat and embeddings are disabled in this branch so it cannot fall back to a paid API. The AI endpoint is limited to 10 requests per user per minute. Before an enabled Groq request, the app blocks text containing known student names/admission numbers, email addresses, phone numbers or date-like identifiers. This is a safeguard, not a guarantee for unknown or indirect identifying details: never upload student records or ask about a specific student. Leave Groq unconfigured for the strictest zero-cost operation.

## Backups and redeployment

Supabase Free has no automatic database backups. Before changing the schema or any demo data, export a copy using a trusted PostgreSQL client and a secret-safe connection mechanism, for example:

```powershell
pg_dump --format=custom --file school-management-demo.dump --dbname "host=<session-pooler-host> port=5432 dbname=postgres user=postgres.<project-ref> sslmode=verify-full"
```

The client prompts for the password; do not put it in shell history or a committed file. Store backup files outside the Git repository. To restore, create a new compatible PostgreSQL database and use `pg_restore` with a protected connection mechanism.

Code changes are made on `deployment/postgresql-free`; after publishing that branch, review changes before merging. The Render service is configured for manual deploys. In Render, choose the service and deploy the latest commit only after reviewing the build. The database and private objects remain on Supabase when the app restarts or redeploys. If Supabase pauses from inactivity, resume the project from its dashboard; its data remains available within the documented restore window.
