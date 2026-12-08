param(
    [ValidateSet("ReadOnly", "InfoWrite", "FullWrite")]
    [string]$ServerMaxMode = "ReadOnly",
    [switch]$UpdateAntigravity = $true,
    [switch]$UpdateClaudeDesktop
)

$ErrorActionPreference = "Stop"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Write-JsonNoBom([string]$Path, $Object) {
    $json = ($Object | ConvertTo-Json -Depth 10) + "`n"
    [System.IO.File]::WriteAllText($Path, $json, $Utf8NoBom)
}

function Set-JsonProp($Obj, [string]$Name, $Value) {
    if ($Obj.PSObject.Properties.Name -contains $Name) {
        $Obj.$Name = $Value
    } else {
        $Obj | Add-Member -MemberType NoteProperty -Name $Name -Value $Value
    }
}

$Root = Split-Path -Parent $PSScriptRoot
$ServerExe = Join-Path $Root "dist\server\VibeRevit.McpServer.exe"
$ProfilePath = Join-Path $Root "profiles\house-plan-5.json"
$LogDir = Join-Path $Root "logs"
$BackupsDir = Join-Path $Root "backups"
$SnippetsDir = Join-Path $Root "docs\clients"

New-Item -ItemType Directory -Path $BackupsDir -Force | Out-Null
New-Item -ItemType Directory -Path $SnippetsDir -Force | Out-Null
New-Item -ItemType Directory -Path $LogDir -Force | Out-Null

$serverEntry = [ordered]@{
    command  = $ServerExe
    args     = @()
    disabled = $false
    env      = [ordered]@{
        VIBE_REVIT_MAX_MODE = $ServerMaxMode
        VIBE_REVIT_PROFILE  = $ProfilePath
        VIBE_REVIT_LOG_DIR  = $LogDir
        VIBE_REVIT_UNITS    = "mm"
    }
}

$claudeEntry = [ordered]@{
    command = $ServerExe
    args    = @()
    env     = $serverEntry.env
}

# 1. Generate client configuration snippets (UTF-8 without BOM)
$claudeDesktopSnippetPath = Join-Path $SnippetsDir "claude_desktop_config.snippet.json"
Write-JsonNoBom $claudeDesktopSnippetPath ([ordered]@{
    mcpServers = [ordered]@{
        "vibe-revit" = $claudeEntry
    }
})

$claudeCodeSnippetPath = Join-Path $SnippetsDir "claude_code.mcp.json"
Write-JsonNoBom $claudeCodeSnippetPath ([ordered]@{
    mcpServers = [ordered]@{
        "vibe-revit" = [ordered]@{
            type    = "stdio"
            command = $ServerExe
            args    = @()
            env     = $serverEntry.env
        }
    }
})

Write-Host "[Clients] Wrote UTF-8 (no BOM) config snippets to $SnippetsDir" -ForegroundColor Green

# 2. Update Antigravity mcp_config.json (both ~/.gemini/config/mcp_config.json and ~/.gemini/antigravity/mcp_config.json)
if ($UpdateAntigravity) {
    $agyPaths = @(
        @{ Label = "gemini-config"; Path = (Join-Path $env:USERPROFILE ".gemini\config\mcp_config.json") },
        @{ Label = "antigravity";   Path = (Join-Path $env:USERPROFILE ".gemini\antigravity\mcp_config.json") }
    )

    foreach ($target in $agyPaths) {
        $cfgPath = $target.Path
        if (-not (Test-Path $cfgPath)) { continue }

        $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
        $bak = Join-Path $BackupsDir "$($target.Label)_mcp_config_${stamp}.json.bak"
        Copy-Item $cfgPath $bak -Force
        Write-Host "[Antigravity:$($target.Label)] Backed up config to $bak" -ForegroundColor Yellow

        $raw = Get-Content $cfgPath -Raw | ConvertFrom-Json
        if (-not $raw.mcpServers) {
            Set-JsonProp $raw "mcpServers" ([pscustomobject]@{})
        }

        # Migrate back any previously moved _disabled_mcpServers entries as native disabled=true entries
        if ($raw.PSObject.Properties.Name -contains "_disabled_mcpServers") {
            foreach ($prop in $raw._disabled_mcpServers.PSObject.Properties) {
                $val = $prop.Value
                Set-JsonProp $val "disabled" $true
                Set-JsonProp $raw.mcpServers $prop.Name $val
            }
            $raw.PSObject.Properties.Remove("_disabled_mcpServers")
        }

        # Disable broken v1 / uninstalled community entries in place using native "disabled": true
        foreach ($brokenKey in @("vibe-revit-mcp", "mcp-server-for-revit")) {
            if ($raw.mcpServers.PSObject.Properties.Name -contains $brokenKey) {
                Set-JsonProp $raw.mcpServers.$brokenKey "disabled" $true
                Write-Host "  Set '$brokenKey' disabled=true (preserved in place)." -ForegroundColor Yellow
            }
        }

        $entryObj = ($serverEntry | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
        Set-JsonProp $raw.mcpServers "vibe-revit" $entryObj

        Write-JsonNoBom $cfgPath $raw
        Write-Host "[Antigravity:$($target.Label)] Registered 'vibe-revit' (VIBE_REVIT_MAX_MODE=$ServerMaxMode) in $cfgPath" -ForegroundColor Green
    }
}

# 3. Optionally update Claude Desktop config if requested and installed
if ($UpdateClaudeDesktop) {
    $cdConfigPath = Join-Path $env:APPDATA "Claude\claude_desktop_config.json"
    if (Test-Path $cdConfigPath) {
        $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
        $bak = Join-Path $BackupsDir "claude_desktop_config_${stamp}.json.bak"
        Copy-Item $cdConfigPath $bak -Force
        $raw = Get-Content $cdConfigPath -Raw | ConvertFrom-Json
        if (-not $raw.mcpServers) {
            Set-JsonProp $raw "mcpServers" ([pscustomobject]@{})
        }
        $entryObj = ($claudeEntry | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
        Set-JsonProp $raw.mcpServers "vibe-revit" $entryObj
        Write-JsonNoBom $cdConfigPath $raw
        Write-Host "[Claude Desktop] Updated $cdConfigPath (backup at $bak)" -ForegroundColor Green
    } else {
        Write-Host "[Claude Desktop] No existing config at $cdConfigPath; use snippet $claudeDesktopSnippetPath." -ForegroundColor Yellow
    }
}
