[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BackupDirectory,
    [Parameter(Mandatory)][string]$TargetProjectRef,
    [Parameter(Mandatory)][string]$DatabaseHost,
    [Parameter(Mandatory)][string]$DatabaseUser,
    [Parameter(Mandatory)][string]$RootCertificatePath,
    [ValidateRange(1, 65535)][int]$DatabasePort = 5432,
    [string]$DatabaseName = 'postgres',
    [string]$Bucket = 'school-photos'
)

$ErrorActionPreference = 'Stop'

function Get-RequiredCommandPath([string]$Name) {
    $command = Get-Command $Name -ErrorAction Stop
    return $command.Source
}

$backupPath = [IO.Path]::GetFullPath($BackupDirectory)
$manifestPath = Join-Path $backupPath 'manifest.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw 'The backup manifest is missing.'
}

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($TargetProjectRef -eq $manifest.sourceProjectRef) {
    throw 'Restore requires a separate recovery/test project. The source project is not an allowed target.'
}
if ($Bucket -ne $manifest.storageBucket) {
    throw 'The restore bucket must match the bucket recorded in the backup manifest.'
}

$dumpPath = Join-Path $backupPath $manifest.databaseArchive
$storageDirectory = Join-Path $backupPath "storage\$Bucket"
if (-not (Test-Path -LiteralPath $dumpPath -PathType Leaf)) { throw 'The database archive is missing.' }
if ((Get-FileHash -LiteralPath $dumpPath -Algorithm SHA256).Hash -ne $manifest.databaseArchiveSha256) {
    throw 'The database archive hash does not match the manifest.'
}
if (-not (Test-Path -LiteralPath $storageDirectory -PathType Container)) {
    throw 'The Storage files directory is missing.'
}
$actualStorageFiles = @(
    Get-ChildItem -LiteralPath $storageDirectory -File -Recurse | ForEach-Object {
        [ordered]@{
            path = [IO.Path]::GetRelativePath($storageDirectory, $_.FullName).Replace('\', '/')
            length = $_.Length
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    } | Sort-Object path
)
$expectedStorageFiles = @($manifest.storageFiles | Sort-Object path)
if (($actualStorageFiles.Count -ne [int]$manifest.storageFileCount) -or ($expectedStorageFiles.Count -ne $actualStorageFiles.Count)) {
    throw 'Storage file count does not match the backup manifest.'
}
for ($index = 0; $index -lt $actualStorageFiles.Count; $index++) {
    $actual = $actualStorageFiles[$index]
    $expected = $expectedStorageFiles[$index]
    if ($actual.path -cne $expected.path -or $actual.length -ne $expected.length -or $actual.sha256 -cne $expected.sha256) {
        throw "Storage backup integrity check failed for object '$($actual.path)'."
    }
}

$certificatePath = [IO.Path]::GetFullPath($RootCertificatePath)
if (-not (Test-Path -LiteralPath $certificatePath -PathType Leaf)) {
    throw 'The target Supabase root CA certificate was not found.'
}

$pgRestore = Get-RequiredCommandPath 'pg_restore'
$supabase = Get-RequiredCommandPath 'supabase'
$confirmation = Read-Host "Target must be a separate project with an empty database and private empty '$Bucket' bucket. Type the target project ref to continue"
if ($confirmation -cne $TargetProjectRef) { throw 'Restore cancelled because the target project ref did not match.' }

$oldPassword = $env:PGPASSWORD
$oldSslMode = $env:PGSSLMODE
$oldRootCertificate = $env:PGSSLROOTCERT
$securePassword = Read-Host 'Target database password' -AsSecureString
$passwordPointer = [IntPtr]::Zero
$restoreListPath = Join-Path ([IO.Path]::GetTempPath()) "school-restore-$([Guid]::NewGuid().ToString('N')).list"

try {
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    $env:PGSSLMODE = 'verify-full'
    $env:PGSSLROOTCERT = $certificatePath

    # The target project already has a public schema. Exclude only the archive's
    # CREATE SCHEMA public entry; do not drop anything from the destination.
    $archiveList = @(& $pgRestore --list $dumpPath)
    if ($LASTEXITCODE -ne 0) { throw 'pg_restore could not read the database archive.' }
    $restoreList = @($archiveList | Where-Object { $_ -notmatch '^\d+;\s+\d+\s+\d+\s+SCHEMA - public\b' })
    [IO.File]::WriteAllLines($restoreListPath, [string[]]$restoreList, [Text.UTF8Encoding]::new($false))

    # No --clean or --create: restore only into a separate, empty target.
    # A single transaction prevents a half-restored schema/data set.
    $restoreArguments = @(
        '--exit-on-error', '--single-transaction', '--no-owner', '--no-acl', '--no-password',
        "--use-list=$restoreListPath", '--host', $DatabaseHost, '--port', "$DatabasePort",
        '--username', $DatabaseUser, '--dbname', $DatabaseName, $dumpPath
    )
    & $pgRestore @restoreArguments
    if ($LASTEXITCODE -ne 0) { throw "pg_restore failed with exit code $LASTEXITCODE." }
}
finally {
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    $env:PGPASSWORD = $oldPassword
    $env:PGSSLMODE = $oldSslMode
    $env:PGSSLROOTCERT = $oldRootCertificate
    $securePassword.Dispose()
    if (Test-Path -LiteralPath $restoreListPath) { Remove-Item -LiteralPath $restoreListPath -Force }
}

$storageArguments = @(
    'storage', 'cp', $storageDirectory, "ss:///$Bucket",
    "--remote=$TargetProjectRef", '--recursive', '--experimental'
)
& $supabase @storageArguments
if ($LASTEXITCODE -ne 0) { throw "Supabase Storage restore failed with exit code $LASTEXITCODE." }

Write-Output "Restore completed in separate project $TargetProjectRef. Verify schema, Identity, record counts, and images before switching the application."
