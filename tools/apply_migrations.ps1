param(
    [string]$ConnectionString = "Server=localhost;Database=SHOUTECH_MST;User Id=sa;Password=YourStrong!Pass;TrustServerCertificate=True;",
    [string]$MigrationsPath = "dba\\mig"
)

Write-Host "Applying SQL migrations from $MigrationsPath to $ConnectionString"

if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    Write-Warning "sqlcmd not found in PATH. Install Microsoft mssql-tools or run this script on a machine with sqlcmd.";
}

$files = Get-ChildItem -Path $MigrationsPath -Filter "*.sql" | Sort-Object Name
foreach ($f in $files) {
    Write-Host "Applying: $($f.Name)"
    try {
        if (Get-Command sqlcmd -ErrorAction SilentlyContinue) {
            sqlcmd -S localhost -U sa -P "YourStrong!Pass" -d master -i $f.FullName
        } else {
            Write-Host "SKIP: sqlcmd not available. Review $($f.FullName) and apply manually."
        }
    } catch {
        Write-Error "Failed to apply $($f.Name): $_"
        exit 1
    }
}

Write-Host "Migrations applied (or skipped where sqlcmd unavailable)."
