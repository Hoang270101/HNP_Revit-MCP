using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;

namespace VibeRevit.Addin.Ribbon;

[Transaction(TransactionMode.Manual)]
public sealed class CycleAccessModeCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (App.Safety is null || App.BridgeHost is null)
        {
            TaskDialog.Show("VibeRevit MCP v2", "Add-in not initialized.");
            return Result.Failed;
        }

        var next = App.Safety.CycleAccessMode();
        App.BridgeHost.RefreshSessionFile(
            commandData.Application.Application,
            commandData.Application.ActiveUIDocument?.Document?.Title);
        App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);

        var detail = next switch
        {
            AccessMode.ReadOnly => "All writes blocked. Queries, QA checks, schedules, exports & flex-tests only.",
            AccessMode.InfoWrite => "Information & 2D documentation writes allowed (parameters, finishes, materials, views, sheets, tags, zero-shift wall fixes). 3D geometry writes blocked.",
            AccessMode.FullWrite => "Full writes allowed on SCRATCH models (*-mcp-test) and .rfa families. Production models (Home_ARC/Home_STR/Home_MEP) remain blocked by Document Guard unless overridden.",
            _ => ""
        };

        TaskDialog.Show("VibeRevit MCP v2 — Mode", $"Revit Add-in access mode is now: {next}\n\n{detail}");
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleProtectedGeometryCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (App.Safety is null || App.BridgeHost is null)
        {
            TaskDialog.Show("VibeRevit MCP v2", "Add-in not initialized.");
            return Result.Failed;
        }

        if (App.Safety.AllowProtectedGeometry)
        {
            App.Safety.SetAllowProtectedGeometry(false);
            App.BridgeHost.RefreshSessionFile(
                commandData.Application.Application,
                commandData.Application.ActiveUIDocument?.Document?.Title);
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
            TaskDialog.Show("VibeRevit MCP v2 — Document Guard", "Protected model geometry guard restored to BLOCKED.");
            return Result.Succeeded;
        }

        var confirm = new TaskDialog("VibeRevit MCP v2 — Production Override")
        {
            MainInstruction = "Allow geometry writes on protected production models?",
            MainContent =
                "Normally Home_ARC.rvt, Home_STR.rvt, and Home_MEP.rvt are hard-blocked from geometry creation/modification in code.\n\n" +
                "Only enable this override if you intentionally want MCP to modify 3D geometry in a production model. " +
                "This override resets to BLOCKED whenever Revit restarts, and also requires VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1 in the MCP client.",
            CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
            DefaultButton = TaskDialogResult.No
        };

        if (confirm.Show() == TaskDialogResult.Yes)
        {
            App.Safety.SetAllowProtectedGeometry(true);
            App.BridgeHost.RefreshSessionFile(
                commandData.Application.Application,
                commandData.Application.ActiveUIDocument?.Document?.Title);
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
        }

        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleUnsafeScriptCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (App.Safety is null || App.BridgeHost is null)
        {
            TaskDialog.Show("VibeRevit MCP v2", "Add-in not initialized.");
            return Result.Failed;
        }

        if (App.Safety.AllowUnsafeScript)
        {
            App.Safety.SetAllowUnsafeScript(false);
            App.BridgeHost.RefreshSessionFile(
                commandData.Application.Application,
                commandData.Application.ActiveUIDocument?.Document?.Title);
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
            TaskDialog.Show("VibeRevit MCP v2 — Script Escape Hatch", "Unsafe C# script execution (run_revit_script) is now OFF.");
            return Result.Succeeded;
        }

        var confirm = new TaskDialog("VibeRevit MCP v2 — Enable Unsafe C# Script?")
        {
            MainInstruction = "Enable optional C# script escape hatch (run_revit_script)?",
            MainContent =
                "Enabling this lets MCP run arbitrary C# code inside this Revit process (requires FullWrite mode AND VIBE_REVIT_ALLOW_SCRIPT=1 in your MCP client config).\n\n" +
                "Protected production models (Home_ARC / Home_STR / Home_MEP) remain BLOCKED unless Protected Override is also enabled.\n\n" +
                "This toggle automatically resets to OFF whenever Revit restarts.",
            CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
            DefaultButton = TaskDialogResult.No
        };

        if (confirm.Show() == TaskDialogResult.Yes)
        {
            App.Safety.SetAllowUnsafeScript(true);
            App.BridgeHost.RefreshSessionFile(
                commandData.Application.Application,
                commandData.Application.ActiveUIDocument?.Document?.Title);
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
        }

        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleBridgeCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (App.BridgeHost is null || App.Safety is null)
        {
            TaskDialog.Show("VibeRevit MCP v2", "Bridge host not initialized.");
            return Result.Failed;
        }

        if (App.BridgeHost.IsRunning)
        {
            App.BridgeHost.Stop();
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
            TaskDialog.Show("VibeRevit MCP v2", $"Named-pipe bridge STOPPED ({App.BridgeHost.PipeName}).");
        }
        else
        {
            App.BridgeHost.Start();
            App.BridgeHost.RefreshSessionFile(
                commandData.Application.Application,
                commandData.Application.ActiveUIDocument?.Document?.Title);
            App.Ribbon?.RefreshLabels(App.Safety, App.BridgeHost);
            TaskDialog.Show("VibeRevit MCP v2", $"Named-pipe bridge STARTED (\\\\.\\pipe\\{App.BridgeHost.PipeName}).");
        }

        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ShowStatusCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var bridge = App.BridgeHost;
        var safety = App.Safety;
        var activeDoc = commandData.Application.ActiveUIDocument?.Document;
        var isProtected = activeDoc is not null && (safety?.DocumentGuard.IsProtectedDocument(activeDoc.Title, activeDoc.PathName) ?? false);
        var lastUndo = safety?.LastUndo ?? default;
        var logDir = App.Logger?.LogDirectory;

        var text =
            $"VibeRevit MCP v2 (v2.5 — Full Suite)\n" +
            $"==================================================\n" +
            $"Bridge State:          {(bridge?.IsRunning == true ? "RUNNING" : "STOPPED")}\n" +
            $"Named Pipe:            \\\\.\\pipe\\{bridge?.PipeName ?? "(none)"}\n" +
            $"Session File:          {bridge?.SessionFilePath ?? "(none)"}\n" +
            $"Revit PID:             {Environment.ProcessId}\n" +
            $"Revit Version:         {commandData.Application.Application.VersionName} ({commandData.Application.Application.VersionBuild})\n" +
            $".NET Runtime:          {RuntimeInformation.FrameworkDescription}\n\n" +
            $"Access Mode (Ribbon):  {safety?.AccessMode}\n" +
            $"Protected Guard:       {(safety?.AllowProtectedGeometry == true ? "OVERRIDE ENABLED" : "BLOCKED")}\n" +
            $"Script Escape Hatch:   {(safety?.AllowUnsafeScript == true ? "ON" : "OFF")}\n" +
            $"Active Document:       {activeDoc?.Title ?? "(none)"} {(isProtected ? "[PROTECTED]" : "[scratch/unprotected]")}\n\n" +
            $"Requests Handled:      {bridge?.RequestCount ?? 0}\n" +
            $"Registered Commands:   {App.Queue?.RegisteredMethods.Count ?? 0}\n" +
            $"Last MCP Undo Group:   {lastUndo.GroupName ?? "(none)"}\n" +
            $"Logs Directory:        {logDir ?? "(none)"}\n" +
            $"Last Error:            {bridge?.LastError ?? "none"}";

        ShowStatusWindow(commandData.Application.MainWindowHandle, text, logDir);
        return Result.Succeeded;
    }

    private static void ShowStatusWindow(IntPtr revitHandle, string statusText, string? logDir)
    {
        var win = new Window
        {
            Title = "VibeRevit MCP v2 — Status & Logs",
            Width = 620,
            Height = 430,
            MinWidth = 480,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResizeWithGrip,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 249, 250))
        };

        if (revitHandle != IntPtr.Zero)
        {
            new WindowInteropHelper(win).Owner = revitHandle;
        }

        var root = new System.Windows.Controls.Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var box = new System.Windows.Controls.TextBox
        {
            Text = statusText,
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12.5,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(10),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(208, 213, 221)),
            BorderThickness = new Thickness(1)
        };
        System.Windows.Controls.Grid.SetRow(box, 0);
        root.Children.Add(box);

        var btnBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        System.Windows.Controls.Grid.SetRow(btnBar, 1);

        var copyBtn = new Button
        {
            Content = "Copy",
            MinWidth = 96,
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 132, 198)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(39, 102, 160)),
            FontWeight = FontWeights.SemiBold
        };
        copyBtn.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(statusText);
                copyBtn.Content = "Copied ✓";
            }
            catch
            {
                try
                {
                    Clipboard.SetDataObject(statusText, true);
                    copyBtn.Content = "Copied ✓";
                }
                catch
                {
                    copyBtn.Content = "Copy failed";
                }
            }
        };
        btnBar.Children.Add(copyBtn);

        if (!string.IsNullOrWhiteSpace(logDir) && Directory.Exists(logDir))
        {
            var openLogsBtn = new Button
            {
                Content = "Open Logs Folder",
                MinWidth = 126,
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 0)
            };
            openLogsBtn.Click += (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{logDir}\"") { UseShellExecute = true });
                }
                catch { /* ignore */ }
            };
            btnBar.Children.Add(openLogsBtn);
        }

        var closeBtn = new Button
        {
            Content = "Close",
            MinWidth = 84,
            Height = 30,
            Padding = new Thickness(12, 0, 12, 0),
            IsCancel = true
        };
        closeBtn.Click += (_, _) => win.Close();
        btnBar.Children.Add(closeBtn);

        root.Children.Add(btnBar);
        win.Content = root;
        win.ShowDialog();
    }
}
