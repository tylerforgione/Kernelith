param(
    [string]$Adapter,
    [switch]$Sweep
)

$root = Split-Path -Parent $PSScriptRoot
if ($Adapter) { $env:KERNELITH_ADAPTER = $Adapter}

function Step([string]$Name, [scriptblock]$Command) {
    Write-Host "`n=== $Name ===" -ForegroundColor Cyan
    $sw = [Diagnostics.Stopwatch]::StartNew()
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Failed: $Name (exit code $LASTEXITCODE)"}
    Write-Host ("ok: {0} in {1:F1} s" -f $Name, $sw.Elapsed.TotalSeconds) -ForegroundColor Green
}

$benchArgs = @()
if ($sweep) { $benchArgs += '--sweep'}

$failed = $false
Push-Location $root
try {
    Step 'build'      { dotnet build -c Release }
    Step 'tests'      { dotnet test --no-build -c Release }
    Step 'validation' { dotnet run --project bench/Kernelith.Bench -c Release --no-build -- --debug }
    Step 'bench'      { dotnet run --project bench/Kernelith.Bench -c Release --no-build -- @benchArgs }
    Write-Host "`nAll checks passed on $env:COMPUTERNAME." -ForegroundColor Green
}
catch {
    Write-Host "`n$_" -ForegroundColor Red
    $failed = $true
}
finally {
    Pop-Location
}
if ($failed) { exit 1 }