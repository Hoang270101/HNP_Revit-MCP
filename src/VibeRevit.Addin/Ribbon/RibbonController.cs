using System.Reflection;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Revit.Bridge;
using VibeRevit.Revit.Safety;

namespace VibeRevit.Addin.Ribbon;

public sealed class RibbonController
{
    private PushButton? _modeButton;
    private PushButton? _protectedButton;
    private PushButton? _scriptButton;
    private PushButton? _bridgeButton;

    public void Create(UIControlledApplication application, RevitSafetyState safety, PipeBridgeHost bridge)
    {
        var panel = application.CreateRibbonPanel("Vibe MCP");
        var asmPath = Assembly.GetExecutingAssembly().Location;

        var (modeLg, modeSm) = RibbonIcons.GetModeIcons(safety.AccessMode);
        var (modeTip, modeLong) = FormatModeTooltip(safety.AccessMode);
        var modeData = new PushButtonData(
            "VIBE_MCP_V2_MODE",
            FormatModeLabel(safety.AccessMode),
            asmPath,
            typeof(CycleAccessModeCommand).FullName!)
        {
            ToolTip = modeTip,
            LongDescription = modeLong,
            LargeImage = modeLg,
            Image = modeSm
        };
        _modeButton = panel.AddItem(modeData) as PushButton;

        var (protLg, protSm) = RibbonIcons.GetProtectedIcons(safety.AllowProtectedGeometry);
        var (protTip, protLong) = FormatProtectedTooltip(safety.AllowProtectedGeometry);
        var protectedData = new PushButtonData(
            "VIBE_MCP_V2_PROTECTED",
            FormatProtectedLabel(safety.AllowProtectedGeometry),
            asmPath,
            typeof(ToggleProtectedGeometryCommand).FullName!)
        {
            ToolTip = protTip,
            LongDescription = protLong,
            LargeImage = protLg,
            Image = protSm
        };
        _protectedButton = panel.AddItem(protectedData) as PushButton;

        var (scriptLg, scriptSm) = RibbonIcons.GetScriptIcons(safety.AllowUnsafeScript);
        var (scriptTip, scriptLong) = FormatScriptTooltip(safety.AllowUnsafeScript);
        var scriptData = new PushButtonData(
            "VIBE_MCP_V2_SCRIPT",
            FormatScriptLabel(safety.AllowUnsafeScript),
            asmPath,
            typeof(ToggleUnsafeScriptCommand).FullName!)
        {
            ToolTip = scriptTip,
            LongDescription = scriptLong,
            LargeImage = scriptLg,
            Image = scriptSm
        };
        _scriptButton = panel.AddItem(scriptData) as PushButton;

        var (bridgeLg, bridgeSm) = RibbonIcons.GetBridgeIcons(true);
        var (bridgeTip, bridgeLong) = FormatBridgeTooltip(true);
        var bridgeData = new PushButtonData(
            "VIBE_MCP_V2_BRIDGE",
            FormatBridgeLabel(true),
            asmPath,
            typeof(ToggleBridgeCommand).FullName!)
        {
            ToolTip = bridgeTip,
            LongDescription = bridgeLong,
            LargeImage = bridgeLg,
            Image = bridgeSm
        };
        _bridgeButton = panel.AddItem(bridgeData) as PushButton;

        var (statusLg, statusSm) = RibbonIcons.GetStatusIcons();
        var statusData = new PushButtonData(
            "VIBE_MCP_V2_STATUS",
            "Status &\nLogs",
            asmPath,
            typeof(ShowStatusCommand).FullName!)
        {
            ToolTip = "Inspect bridge pipe, .NET runtime, active safety mode, last undo group, and log paths.",
            LongDescription = "Opens the VibeRevit Status & Logs window where you can copy full diagnostic info to the clipboard or jump straight to the JSONL operations log folder.",
            LargeImage = statusLg,
            Image = statusSm
        };
        panel.AddItem(statusData);
    }

    public void RefreshLabels(RevitSafetyState safety, PipeBridgeHost bridge)
    {
        if (_modeButton is not null)
        {
            _modeButton.ItemText = FormatModeLabel(safety.AccessMode);
            var (lg, sm) = RibbonIcons.GetModeIcons(safety.AccessMode);
            if (lg is not null) _modeButton.LargeImage = lg;
            if (sm is not null) _modeButton.Image = sm;
            var (tip, longDesc) = FormatModeTooltip(safety.AccessMode);
            _modeButton.ToolTip = tip;
            _modeButton.LongDescription = longDesc;
        }
        if (_protectedButton is not null)
        {
            _protectedButton.ItemText = FormatProtectedLabel(safety.AllowProtectedGeometry);
            var (lg, sm) = RibbonIcons.GetProtectedIcons(safety.AllowProtectedGeometry);
            if (lg is not null) _protectedButton.LargeImage = lg;
            if (sm is not null) _protectedButton.Image = sm;
            var (tip, longDesc) = FormatProtectedTooltip(safety.AllowProtectedGeometry);
            _protectedButton.ToolTip = tip;
            _protectedButton.LongDescription = longDesc;
        }
        if (_scriptButton is not null)
        {
            _scriptButton.ItemText = FormatScriptLabel(safety.AllowUnsafeScript);
            var (lg, sm) = RibbonIcons.GetScriptIcons(safety.AllowUnsafeScript);
            if (lg is not null) _scriptButton.LargeImage = lg;
            if (sm is not null) _scriptButton.Image = sm;
            var (tip, longDesc) = FormatScriptTooltip(safety.AllowUnsafeScript);
            _scriptButton.ToolTip = tip;
            _scriptButton.LongDescription = longDesc;
        }
        if (_bridgeButton is not null)
        {
            _bridgeButton.ItemText = FormatBridgeLabel(bridge.IsRunning);
            var (lg, sm) = RibbonIcons.GetBridgeIcons(bridge.IsRunning);
            if (lg is not null) _bridgeButton.LargeImage = lg;
            if (sm is not null) _bridgeButton.Image = sm;
            var (tip, longDesc) = FormatBridgeTooltip(bridge.IsRunning);
            _bridgeButton.ToolTip = tip;
            _bridgeButton.LongDescription = longDesc;
        }
    }

    private static string FormatModeLabel(AccessMode mode) => $"Mode:\n{mode}";
    private static string FormatProtectedLabel(bool allowed) => allowed ? "Protected:\nOVERRIDE" : "Protected:\nBLOCKED";
    private static string FormatScriptLabel(bool allowed) => allowed ? "Script:\nON" : "Script:\nOFF";
    private static string FormatBridgeLabel(bool running) => running ? "Bridge:\nON" : "Bridge:\nOFF";

    private static (string ToolTip, string LongDescription) FormatModeTooltip(AccessMode mode) => mode switch
    {
        AccessMode.ReadOnly => (
            "Current: ReadOnly — Queries, QA checks, schedules, exports & flex-tests only (all writes blocked).\nClick to switch to: InfoWrite — Allows metadata, materials, finishes & 2D documentation writes (no 3D geometry edits).",
            "ReadOnly (default on startup) prevents every model modification. Clicking cycles to InfoWrite, which unlocks parameters, materials, finishes, views, sheets, tags, dimensions, graphic overrides, and zero-shift wall-finish fixes without changing 3D geometry. AI cannot escalate this mode."
        ),
        AccessMode.InfoWrite => (
            "Current: InfoWrite — Allows parameters, materials, finishes, views, sheets, tags, annotations & zero-shift wall fixes (3D geometry blocked).\nClick to switch to: FullWrite — Allows 3D modeling, MEP routing & family creation on scratch/unprotected models.",
            "InfoWrite is safe for everyday Information-First BIM work on both production and scratch models. Clicking cycles to FullWrite, enabling 3D geometry and family authoring on scratch copies (e.g., *-mcp-test) while keeping Home_ARC/Home_STR/Home_MEP guarded unless Protected Override is turned on."
        ),
        AccessMode.FullWrite => (
            "Current: FullWrite — Allows 3D modeling, MEP routing & family creation on scratch/unprotected models (Home_ARC/STR/MEP guarded).\nClick to switch to: ReadOnly — Blocks all writes; queries, QA checks & exports only.",
            "FullWrite unlocks all modeling, MEP, and Family Editor geometry writes on unprotected/scratch models (production models stay hard-blocked unless Protected Override is also enabled). Clicking cycles back to ReadOnly."
        ),
        _ => ("Cycle MCP access mode: ReadOnly -> InfoWrite -> FullWrite.", "")
    };

    private static (string ToolTip, string LongDescription) FormatProtectedTooltip(bool allowOverride) => allowOverride
        ? (
            "Current: Protected OVERRIDE — 3D geometry writes are temporarily allowed on Home_ARC, Home_STR & Home_MEP (if FullWrite & server env allow).\nClick to switch to: Protected BLOCKED — Immediately restores hard protection on production models.",
            "Production model override is active for this Revit session and automatically resets to BLOCKED on restart. Click now to re-lock Home_ARC, Home_STR, and Home_MEP against geometry edits."
        )
        : (
            "Current: Protected BLOCKED — Home_ARC, Home_STR & Home_MEP are hard-blocked from 3D geometry writes.\nClick to switch to: Protected OVERRIDE — Temporarily allows geometry writes on production models (confirmation required).",
            "Hard-enforced Document Guard protecting production models while allowing geometry writes on scratch copies (*-mcp-test) and InfoWrite metadata on all models. Enabling OVERRIDE requires confirmation, resets on restart, and also requires VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1."
        );

    private static (string ToolTip, string LongDescription) FormatScriptTooltip(bool allowScript) => allowScript
        ? (
            "Current: Script ON — Custom C# scripts (run_revit_script) are permitted in FullWrite on unprotected models.\nClick to switch to: Script OFF — Immediately disables custom C# script execution.",
            "The optional out-of-process Roslyn script escape hatch is enabled for this session (still subject to FullWrite, Protected Guard, and VIBE_REVIT_ALLOW_SCRIPT=1). Click to turn it OFF immediately."
        )
        : (
            "Current: Script OFF — Custom C# script execution (run_revit_script) is disabled.\nClick to switch to: Script ON — Enables opt-in C# scripts in FullWrite (confirmation required; resets on restart).",
            "Disabled by default for safety. Clicking prompts for confirmation to enable run_revit_script for this session (also requires VIBE_REVIT_ALLOW_SCRIPT=1 in MCP client config and FullWrite mode)."
        );

    private static (string ToolTip, string LongDescription) FormatBridgeTooltip(bool running) => running
        ? (
            "Current: Bridge ON — Named-pipe bridge is listening for MCP clients.\nClick to switch to: Bridge OFF — Stops the named-pipe server and disconnects MCP clients.",
            "The current-user-only Windows Named Pipe bridge is active. Clicking stops the listener immediately so no MCP commands can reach Revit."
        )
        : (
            "Current: Bridge OFF — Named-pipe bridge is stopped; MCP clients cannot connect.\nClick to switch to: Bridge ON — Starts the named-pipe server so MCP clients can connect.",
            "The bridge is currently paused. Clicking restarts the Named Pipe listener and publishes the session file for MCP discovery."
        );
}
