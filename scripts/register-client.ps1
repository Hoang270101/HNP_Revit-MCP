param(
    [ValidateSet("ReadOnly", "InfoWrite", "FullWrite")]
    [string]$ServerMaxMode = "ReadOnly",
    [ValidateSet("grouped", "single")]
    [string]$Layout = "grouped",
    [string]$Groups = "minimal",
    [bool]$Dynamic = $true,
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

$commonEnv = [ordered]@{
    VIBE_REVIT_MAX_MODE = $ServerMaxMode
    VIBE_REVIT_PROFILE  = $ProfilePath
    VIBE_REVIT_LOG_DIR  = $LogDir
    VIBE_REVIT_UNITS    = "mm"
}

# Canonical 7-server 1-click grouped layout sharing the same VibeRevit.McpServer.exe & Named Pipe
$groupedDefinitions = @(
    @{ Name = "revit-core";   Groups = "core,read,exp"; Disabled = $false; Desc = "Core session, read queries & exports (28 tools)" }
    @{ Name = "revit-info";   Groups = "info";          Disabled = $false; Desc = "Information-First BIM parameters, materials, finishes & zero-shift wall fix (8 tools)" }
    @{ Name = "revit-qa";     Groups = "qa";            Disabled = $false; Desc = "QA audits, 3D clashes, R0-R10 rules & auto-fix (14 tools)" }
    @{ Name = "revit-docs";   Groups = "doc";           Disabled = $true;  Desc = "Views, sheets, viewports, tags, dimensions & overrides (8 tools)" }
    @{ Name = "revit-model";  Groups = "mod";           Disabled = $true;  Desc = "3D modeling, edits & atomic batch on scratch models (25 tools)" }
    @{ Name = "revit-family"; Groups = "fam";           Disabled = $true;  Desc = "Family Editor authoring, flex-test, audit & load (13 tools)" }
    @{ Name = "revit-mep";    Groups = "mep";           Disabled = $true;  Desc = "MEP systems, sloped pipes, ducts, conduits & fixtures (6 tools)" }
)

function New-AntigravityEntry([string[]]$ArgList, [bool]$IsDisabled) {
    return [ordered]@{
        command  = $ServerExe
        args     = @($ArgList)
        disabled = $IsDisabled
        env      = $commonEnv
    }
}

function New-ClaudeDesktopEntry([string[]]$ArgList) {
    return [ordered]@{
        command = $ServerExe
        args    = @($ArgList)
        env     = $commonEnv
    }
}

function New-ClaudeCodeEntry([string[]]$ArgList) {
    return [ordered]@{
        type    = "stdio"
        command = $ServerExe
        args    = @($ArgList)
        env     = $commonEnv
    }
}

$singleArgs = @("--groups", $Groups, "--name", "vibe-revit")
if ($Dynamic) {
    $singleArgs += "--dynamic"
}

# 1. Generate client configuration snippets (UTF-8 without BOM)
$claudeDefaultServers = [ordered]@{}
$claudeAllServers = [ordered]@{}
$claudeCodeServers = [ordered]@{}

if ($Layout -eq "grouped") {
    foreach ($g in $groupedDefinitions) {
        $gArgs = @("--groups", $g.Groups, "--name", $g.Name)
        $claudeAllServers[$g.Name] = New-ClaudeDesktopEntry $gArgs
        if (-not $g.Disabled) {
            $claudeDefaultServers[$g.Name] = New-ClaudeDesktopEntry $gArgs
            $claudeCodeServers[$g.Name] = New-ClaudeCodeEntry $gArgs
        }
    }
} else {
    $claudeDefaultServers["vibe-revit"] = New-ClaudeDesktopEntry $singleArgs
    $claudeCodeServers["vibe-revit"] = New-ClaudeCodeEntry $singleArgs
    foreach ($g in $groupedDefinitions) {
        $gArgs = @("--groups", $g.Groups, "--name", $g.Name)
        $claudeAllServers[$g.Name] = New-ClaudeDesktopEntry $gArgs
    }
}

$claudeDesktopSnippetPath = Join-Path $SnippetsDir "claude_desktop_config.snippet.json"
Write-JsonNoBom $claudeDesktopSnippetPath ([ordered]@{ mcpServers = $claudeDefaultServers })

$claudeAllGroupsPath = Join-Path $SnippetsDir "claude_desktop_all_groups.snippet.json"
Write-JsonNoBom $claudeAllGroupsPath ([ordered]@{ mcpServers = $claudeAllServers })

$claudeDynamicPath = Join-Path $SnippetsDir "claude_desktop_dynamic.snippet.json"
Write-JsonNoBom $claudeDynamicPath ([ordered]@{
    mcpServers = [ordered]@{
        "vibe-revit" = New-ClaudeDesktopEntry @("--groups", "minimal", "--name", "vibe-revit", "--dynamic")
    }
})

$claudeCodeSnippetPath = Join-Path $SnippetsDir "claude_code.mcp.json"
Write-JsonNoBom $claudeCodeSnippetPath ([ordered]@{ mcpServers = $claudeCodeServers })

Write-Host "[Clients] Wrote UTF-8 (no BOM) config snippets ($Layout layout) to $SnippetsDir" -ForegroundColor Green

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

        # Always keep legacy v1 / community servers disabled
        foreach ($legacyKey in @("vibe-revit-mcp", "mcp-server-for-revit")) {
            if ($raw.mcpServers.PSObject.Properties.Name -contains $legacyKey) {
                Set-JsonProp $raw.mcpServers.$legacyKey "disabled" $true
            }
        }

        if ($Layout -eq "grouped") {
            # Disable legacy monolithic 'vibe-revit' so zero duplicate tools appear
            if ($raw.mcpServers.PSObject.Properties.Name -contains "vibe-revit") {
                Set-JsonProp $raw.mcpServers."vibe-revit" "disabled" $true
                Write-Host "  Set legacy 'vibe-revit' disabled=true (replaced by 1-click revit-* groups)." -ForegroundColor Yellow
            }

            foreach ($g in $groupedDefinitions) {
                $gArgs = @("--groups", $g.Groups, "--name", $g.Name)
                $entryObj = (New-AntigravityEntry $gArgs $g.Disabled | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
                Set-JsonProp $raw.mcpServers $g.Name $entryObj
            }

            Write-JsonNoBom $cfgPath $raw
            Write-Host "[Antigravity:$($target.Label)] Registered 7 grouped servers (ON: revit-core, revit-info, revit-qa | OFF: revit-docs, revit-model, revit-family, revit-mep) in $cfgPath" -ForegroundColor Green
        } else {
            # Single-server dynamic layout: disable revit-* grouped entries to avoid duplicates
            foreach ($g in $groupedDefinitions) {
                if ($raw.mcpServers.PSObject.Properties.Name -contains $g.Name) {
                    Set-JsonProp $raw.mcpServers.($g.Name) "disabled" $true
                }
            }

            $entryObj = (New-AntigravityEntry $singleArgs $false | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
            Set-JsonProp $raw.mcpServers "vibe-revit" $entryObj
            Write-JsonNoBom $cfgPath $raw
            Write-Host "[Antigravity:$($target.Label)] Registered single server 'vibe-revit' (args: $($singleArgs -join ' ')) in $cfgPath" -ForegroundColor Green
        }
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

        if ($Layout -eq "grouped") {
            if ($raw.mcpServers.PSObject.Properties.Name -contains "vibe-revit") {
                $raw.mcpServers.PSObject.Properties.Remove("vibe-revit")
            }
            foreach ($kv in $claudeDefaultServers.GetEnumerator()) {
                $entryObj = ($kv.Value | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
                Set-JsonProp $raw.mcpServers $kv.Key $entryObj
            }
        } else {
            foreach ($g in $groupedDefinitions) {
                if ($raw.mcpServers.PSObject.Properties.Name -contains $g.Name) {
                    $raw.mcpServers.PSObject.Properties.Remove($g.Name)
                }
            }
            $entryObj = (New-ClaudeDesktopEntry $singleArgs | ConvertTo-Json -Depth 10 | ConvertFrom-Json)
            Set-JsonProp $raw.mcpServers "vibe-revit" $entryObj
        }

        Write-JsonNoBom $cdConfigPath $raw
        Write-Host "[Claude Desktop] Updated $cdConfigPath ($Layout layout; backup at $bak)" -ForegroundColor Green
    } else {
        Write-Host "[Claude Desktop] No existing config at $cdConfigPath; use snippet $claudeDesktopSnippetPath." -ForegroundColor Yellow
    }
}
