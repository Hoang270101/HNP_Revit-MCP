param(
    [ValidateSet("2025", "2026", "2027")]
    [string]$RevitVersion = "2025",
    [ValidateSet("ReadOnly", "InfoWrite", "FullWrite")]
    [string]$ServerMaxMode = "ReadOnly",
    [ValidateSet("grouped", "single")]
    [string]$Layout = "grouped",
    [string]$Groups = "minimal",
    [bool]$Dynamic = $true,
    [switch]$UpdateAntigravity = $true,
    [switch]$UpdateClaudeDesktop,
    [switch]$SkipTests,
    [switch]$SkipAddinDeploy
)

$ErrorActionPreference = "Stop"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$Root = Split-Path -Parent $PSScriptRoot
$BuildScript = Join-Path $PSScriptRoot "build.ps1"
$RegisterScript = Join-Path $PSScriptRoot "register-client.ps1"

Write-Host "=== VibeRevit MCP v2 Installer (Revit $RevitVersion | Layout: $Layout) ===" -ForegroundColor Cyan

# 1. Build add-in, publish MCP server, run unit tests
& $BuildScript -RevitVersion $RevitVersion -Configuration Release -SkipTests:$SkipTests

# 2. Deploy add-in DLLs and manifest to %APPDATA%\Autodesk\Revit\Addins\<RevitVersion>
#    Uses lock-safe subfolder deployment if Revit currently has the previous DLLs loaded.
if (-not $SkipAddinDeploy) {
    $AddinOut = Join-Path $Root "src\VibeRevit.Addin\bin\Release\R$RevitVersion"
    $ManifestTemplate = Join-Path $Root "src\VibeRevit.Addin\Manifests\VibeRevit.addin.template"
    $RevitAddinsDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
    $TargetManifest = Join-Path $RevitAddinsDir "VibeRevit.addin"
    New-Item -ItemType Directory -Path $RevitAddinsDir -Force | Out-Null

    $defaultFolderName = "VibeRevit"
    $targetFolderName = $defaultFolderName
    $targetAddinDir = Join-Path $RevitAddinsDir $defaultFolderName
    $probeDll = Join-Path $targetAddinDir "VibeRevit.Addin.dll"

    $locked = $false
    if (Test-Path $probeDll) {
        try {
            $fs = [System.IO.File]::Open($probeDll, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
            $fs.Close()
        } catch {
            $locked = $true
        }
    }

    if ($locked) {
        $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
        $targetFolderName = "VibeRevit_$stamp"
        $targetAddinDir = Join-Path $RevitAddinsDir $targetFolderName
        Write-Host "[Deploy] Revit is currently locking '$defaultFolderName'; deploying lock-safe side-by-side folder '$targetFolderName'..." -ForegroundColor Yellow
    } else {
        Write-Host "[Deploy] Copying add-in binaries to $targetAddinDir..." -ForegroundColor Cyan
    }

    New-Item -ItemType Directory -Path $targetAddinDir -Force | Out-Null
    Copy-Item (Join-Path $AddinOut "*") $targetAddinDir -Recurse -Force

    $manifestXml = (Get-Content $ManifestTemplate -Raw).Replace("VibeRevit\VibeRevit.Addin.dll", "$targetFolderName\VibeRevit.Addin.dll")
    [System.IO.File]::WriteAllText($TargetManifest, $manifestXml, $Utf8NoBom)

    # Clean up any older unlocked VibeRevit_* folders
    Get-ChildItem $RevitAddinsDir -Directory -Filter "VibeRevit*" -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne $targetFolderName } | ForEach-Object {
        try {
            Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop
            Write-Host "  Cleaned up old add-in folder: $($_.Name)" -ForegroundColor DarkGray
        } catch {
            Write-Host "  Kept active locked folder '$($_.Name)' until Revit restarts." -ForegroundColor DarkGray
        }
    }

    Write-Host "  Manifest installed: $TargetManifest -> $targetFolderName\VibeRevit.Addin.dll" -ForegroundColor Green
    Write-Host "  Binaries deployed:  $targetAddinDir" -ForegroundColor Green
} else {
    Write-Host "[Deploy] Skipped Revit add-in deployment (-SkipAddinDeploy)." -ForegroundColor Yellow
}

# 3. Register MCP clients & generate snippets
& $RegisterScript -ServerMaxMode $ServerMaxMode -Layout $Layout -Groups $Groups -Dynamic:$Dynamic -UpdateAntigravity:$UpdateAntigravity -UpdateClaudeDesktop:$UpdateClaudeDesktop

Write-Host "`n=== Installation Complete ===" -ForegroundColor Green
if ($SkipAddinDeploy) {
    Write-Host "Next step: Reload MCP servers in your IDE (no Revit restart needed)." -ForegroundColor Yellow
} else {
    Write-Host "Next step: Restart Autodesk Revit $RevitVersion (if open) so it loads the new add-in, and reload MCP in your IDE." -ForegroundColor Yellow
}
