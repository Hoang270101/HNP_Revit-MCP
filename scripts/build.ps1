param(
    [ValidateSet("2025", "2026", "2027", "all")]
    [string]$RevitVersion = "2025",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$AddinProj = Join-Path $Root "src\VibeRevit.Addin\VibeRevit.Addin.csproj"
$ServerProj = Join-Path $Root "src\VibeRevit.McpServer\VibeRevit.McpServer.csproj"
$TestProj = Join-Path $Root "tests\VibeRevit.Tests\VibeRevit.Tests.csproj"
$ServerDist = Join-Path $Root "dist\server"

$versions = if ($RevitVersion -eq "all") { @("2025", "2026", "2027") } else { @($RevitVersion) }

foreach ($rv in $versions) {
    Write-Host "[Build] Revit $rv Add-in ($Configuration)..." -ForegroundColor Cyan
    dotnet build $AddinProj -c $Configuration -p:RevitVersion=$rv --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Add-in build failed for Revit $rv." }

    $outDir = Join-Path $Root "src\VibeRevit.Addin\bin\$Configuration\R$rv"
    $leaked = Get-ChildItem $outDir -Filter "RevitAPI*.dll" -ErrorAction SilentlyContinue
    if ($leaked) {
        throw "Unexpected RevitAPI DLL copied into add-in output: $($leaked.Name -join ', ')"
    }
}

# Stop any running stateless VibeRevit.McpServer.exe so publish can overwrite dist\server cleanly
$runningServers = Get-Process -Name "VibeRevit.McpServer" -ErrorAction SilentlyContinue
if ($runningServers) {
    Write-Host "[Publish] Stopping $($runningServers.Count) running VibeRevit.McpServer process(es) before publish..." -ForegroundColor Yellow
    $runningServers | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

Write-Host "[Publish] VibeRevit.McpServer ($Configuration) -> $ServerDist ..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $ServerDist -Force | Out-Null
dotnet publish $ServerProj -c $Configuration -o $ServerDist --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "MCP Server publish failed." }

if (-not $SkipTests) {
    Write-Host "[Test] Running xUnit test suite..." -ForegroundColor Cyan
    dotnet test $TestProj -c $Configuration --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }
}

Write-Host "`nBuild succeeded." -ForegroundColor Green
