[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectRef,
    [Parameter(Mandatory)][string]$DatabaseHost,
    [Parameter(Mandatory)][string]$DatabaseUser,
    [Parameter(Mandatory)][string]$RootCertificatePath,
    [ValidateRange(1, 65535)][int]$DatabasePort = 5432,
    [string]$DatabaseName = 'postgres',
    [string]$Bucket = 'school-photos',
    [string]$BackupRoot = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'SchoolManagementBackups')
)

$ErrorActionPreference = 'Stop'

function Get-RequiredCommandPath([string]$Name) {
    $command = Get-Command $Name -ErrorAction Stop
    return $command.Source
}

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$backupRootPath = [IO.Path]::GetFullPath($BackupRoot)
$repoPrefix = $repoRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (($backupRootPath.Equals($repoRoot, [StringComparison]::OrdinalIgnoreCase)) -or ($backupRootPath.StartsWith($repoPrefix, [StringComparison]::OrdinalIgnoreCase))) {
    throw 'Backups must be stored outside the Git repository.'
}

$certificatePath = [IO.Path]::GetFullPath($RootCertificatePath)
if (-not (Test-Path -LiteralPath $certificatePath -PathType Leaf)) {
    throw 'The Supabase root CA certificate was not found.'
}

$pgDump = Get-RequiredCommandPath 'pg_dump'
$pgRestore = Get-RequiredCommandPath 'pg_restore'
$supabase = Get-RequiredCommandPath 'supabase'

$timestamp = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')
$backupDirectory = Join-Path $backupRootPath "school-management-$timestamp"
$storageDirectory = Join-Path $backupDirectory "storage\$Bucket"
$dumpPath = Join-Path $backupDirectory 'school-management-public.dump'
New-Item -ItemType Directory -Path $storageDirectory -Force | Out-Null

$oldPassword = $env:PGPASSWORD
$oldSslMode = $env:PGSSLMODE
$oldRootCertificate = $env:PGSSLROOTCERT
$securePassword = Read-Host 'Supabase database password' -AsSecureString
$passwordPointer = [IntPtr]::Zero

try {
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    $env:PGSSLMODE = 'verify-full'
    $env:PGSSLROOTCERT = $certificatePath

    $dumpArguments = @(
        '--format=custom', '--schema=public', '--no-owner', '--no-acl', '--no-password',
        '--host', $DatabaseHost, '--port', "$DatabasePort", '--username', $DatabaseUser,
        '--dbname', $DatabaseName, '--file', $dumpPath
    )
    & $pgDump @dumpArguments
    if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE." }
}
finally {
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    $env:PGPASSWORD = $oldPassword
    $env:PGSSLMODE = $oldSslMode
    $env:PGSSLROOTCERT = $oldRootCertificate
    $securePassword.Dispose()
}

& $pgRestore --list $dumpPath | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'pg_restore could not read the generated archive.' }

$storageArguments = @(
    'storage', 'cp', "ss:///$Bucket", $storageDirectory,
    "--remote=$ProjectRef", '--recursive', '--experimental'
)
& $supabase @storageArguments
if ($LASTEXITCODE -ne 0) { throw "Supabase Storage export failed with exit code $LASTEXITCODE." }

$storageFiles = @(
    Get-ChildItem -LiteralPath $storageDirectory -File -Recurse | ForEach-Object {
        [ordered]@{
            path = [IO.Path]::GetRelativePath($storageDirectory, $_.FullName).Replace('\', '/')
            length = $_.Length
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    }
)
$storageFileCount = $storageFiles.Count
$manifest = [ordered]@{
    createdUtc = [DateTime]::UtcNow.ToString('o')
    sourceProjectRef = $ProjectRef
    database = $DatabaseName
    schema = 'public'
    archiveFormat = 'pg_dump custom'
    databaseArchive = [IO.Path]::GetFileName($dumpPath)
    databaseArchiveSha256 = (Get-FileHash -LiteralPath $dumpPath -Algorithm SHA256).Hash
    storageBucket = $Bucket
    storageFileCount = $storageFileCount
    storageFiles = $storageFiles
    includesDatabasePasswords = $false
    note = 'Supabase-managed auth/storage schemas are not in this application dump; Storage objects are exported separately.'
}
$manifestPath = Join-Path $backupDirectory 'manifest.json'
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))

Write-Output "Backup verified: $backupDirectory"
Write-Output "Database archive SHA-256: $($manifest.databaseArchiveSha256)"
Write-Output "Storage objects copied: $storageFileCount"
