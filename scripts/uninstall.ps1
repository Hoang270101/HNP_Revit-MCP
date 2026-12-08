param(
    [ValidateSet("2025", "2026", "2027")]
    [string]$RevitVersion = "2025"
)

$ErrorActionPreference = "Stop"
$RevitAddinsDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$TargetAddinDir = Join-Path $RevitAddinsDir "VibeRevit"
$TargetManifest = Join-Path $RevitAddinsDir "VibeRevit.addin"

if (Test-Path $TargetManifest) {
    Remove-Item $TargetManifest -Force
    Write-Host "Removed manifest: $TargetManifest" -ForegroundColor Yellow
}
if (Test-Path $TargetAddinDir) {
    Remove-Item $TargetAddinDir -Recurse -Force
    Write-Host "Removed add-in folder: $TargetAddinDir" -ForegroundColor Yellow
}

Write-Host "VibeRevit MCP v2 uninstalled from Revit $RevitVersion. Restart Revit if currently open." -ForegroundColor Green
