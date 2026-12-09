<#
.SYNOPSIS
    Quick 1-command switcher for VibeRevit MCP v2 grouped servers (revit-core, revit-info, revit-qa, revit-docs, revit-model, revit-family, revit-mep) in Antigravity mcp_config.json.
.EXAMPLE
    .\scripts\set-groups.ps1 -Status
    .\scripts\set-groups.ps1 -Preset family
    .\scripts\set-groups.ps1 -Enable docs,mep
    .\scripts\set-groups.ps1 -Disable model
#>
param(
    [ValidateSet("", "minimal", "info-bim", "read-qa", "docs", "family", "mep", "modeling", "all")]
    [string]$Preset = "",
    [string[]]$Enable = @(),
    [string[]]$Disable = @(),
    [switch]$Status
)

$ErrorActionPreference = "Stop"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$allServers = @("revit-core", "revit-info", "revit-qa", "revit-docs", "revit-model", "revit-family", "revit-mep")

$presetMap = @{
    "minimal"  = @("revit-core")
    "info-bim" = @("revit-core", "revit-info", "revit-qa")
    "read-qa"  = @("revit-core", "revit-qa")
    "docs"     = @("revit-core", "revit-docs")
    "family"   = @("revit-core", "revit-family")
    "mep"      = @("revit-core", "revit-mep", "revit-qa")
    "modeling" = @("revit-core", "revit-info", "revit-model")
    "all"      = $allServers
}

function Resolve-ServerName([string]$Token) {
    switch ($Token.Trim().ToLowerInvariant()) {
        "core"         { return "revit-core" }
        "revit-core"   { return "revit-core" }
        "info"         { return "revit-info" }
        "revit-info"   { return "revit-info" }
        "qa"           { return "revit-qa" }
        "revit-qa"     { return "revit-qa" }
        "doc"          { return "revit-docs" }
        "docs"         { return "revit-docs" }
        "revit-docs"   { return "revit-docs" }
        "mod"          { return "revit-model" }
        "model"        { return "revit-model" }
        "modeling"     { return "revit-model" }
        "revit-model"  { return "revit-model" }
        "fam"          { return "revit-family" }
        "family"       { return "revit-family" }
        "revit-family" { return "revit-family" }
        "mep"          { return "revit-mep" }
        "revit-mep"    { return "revit-mep" }
        default        { throw "Unknown group/server '$Token'. Use: core, info, qa, docs, model, family, mep." }
    }
}

function Set-JsonProp($Obj, [string]$Name, $Value) {
    if ($Obj.PSObject.Properties.Name -contains $Name) {
        $Obj.$Name = $Value
    } else {
        $Obj | Add-Member -MemberType NoteProperty -Name $Name -Value $Value
    }
}

$agyPaths = @(
    @{ Label = "gemini-config"; Path = (Join-Path $env:USERPROFILE ".gemini\config\mcp_config.json") },
    @{ Label = "antigravity";   Path = (Join-Path $env:USERPROFILE ".gemini\antigravity\mcp_config.json") }
)

$isQueryOnly = $Status -or ([string]::IsNullOrWhiteSpace($Preset) -and $Enable.Count -eq 0 -and $Disable.Count -eq 0)

$enableList = @()
foreach ($tok in $Enable) {
    foreach ($part in ($tok -split '[,;\s]+' | Where-Object { $_ })) {
        $enableList += (Resolve-ServerName $part)
    }
}
$disableList = @()
foreach ($tok in $Disable) {
    foreach ($part in ($tok -split '[,;\s]+' | Where-Object { $_ })) {
        $disableList += (Resolve-ServerName $part)
    }
}

foreach ($target in $agyPaths) {
    $cfgPath = $target.Path
    if (-not (Test-Path $cfgPath)) { continue }

    $raw = Get-Content $cfgPath -Raw | ConvertFrom-Json
    if (-not $raw.mcpServers) { continue }

    if (-not $isQueryOnly) {
        if (-not [string]::IsNullOrWhiteSpace($Preset)) {
            $wanted = $presetMap[$Preset]
            foreach ($srv in $allServers) {
                if ($raw.mcpServers.PSObject.Properties.Name -contains $srv) {
                    Set-JsonProp $raw.mcpServers.$srv "disabled" (-not ($wanted -contains $srv))
                }
            }
        }
        foreach ($srv in $enableList) {
            if ($raw.mcpServers.PSObject.Properties.Name -contains $srv) {
                Set-JsonProp $raw.mcpServers.$srv "disabled" $false
            }
        }
        foreach ($srv in $disableList) {
            if ($raw.mcpServers.PSObject.Properties.Name -contains $srv) {
                Set-JsonProp $raw.mcpServers.$srv "disabled" $true
            }
        }

        $json = ($raw | ConvertTo-Json -Depth 10) + "`n"
        [System.IO.File]::WriteAllText($cfgPath, $json, $Utf8NoBom)
    }

    Write-Host "`n[$($target.Label)] $cfgPath" -ForegroundColor Cyan
    foreach ($srv in $allServers) {
        if ($raw.mcpServers.PSObject.Properties.Name -contains $srv) {
            $isDisabled = [bool]$raw.mcpServers.$srv.disabled
            $state = if ($isDisabled) { "OFF" } else { "ON " }
            $color = if ($isDisabled) { "DarkGray" } else { "Green" }
            Write-Host ("  [{0}] {1}" -f $state, $srv) -ForegroundColor $color
        }
    }
}

if (-not $isQueryOnly) {
    Write-Host "`nUpdated! Reload MCP servers in your IDE to apply." -ForegroundColor Yellow
}
