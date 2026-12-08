using System.Runtime.InteropServices;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using VibeRevit.Logic;
using VibeRevit.Revit.Bridge;
using VibeRevit.Revit.Handlers;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Addin.Ribbon;

namespace VibeRevit.Addin;

public sealed class App : IExternalApplication
{
    public static OperationLogger? Logger { get; private set; }
    public static RevitSafetyState? Safety { get; private set; }
    public static DialogSuppressor? DialogSuppressor { get; private set; }
    public static CommandQueue? Queue { get; private set; }
    public static PipeBridgeHost? BridgeHost { get; private set; }
    public static RibbonController? Ribbon { get; private set; }

    private UIControlledApplication? _uiControlledApp;

    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            _uiControlledApp = application;
            Logger = new OperationLogger();
            Safety = new RevitSafetyState(ProjectProfile.LoadOrDefault());
            DialogSuppressor = new DialogSuppressor(Logger);

            var registry = new CommandRegistry();
            SpikeHandlers.RegisterAll(registry, Safety, () => Queue, () => BridgeHost);
            QueryHandlers.RegisterAll(registry, Safety);
            ParameterAndMaterialHandlers.RegisterAll(registry, Safety);
            TakeoffAndScheduleHandlers.RegisterAll(registry, Safety);
            ExportHandlers.RegisterAll(registry);
            ModelCheckHandlers.RegisterAll(registry, Safety);
            AdvancedCheckAndAutoFixHandlers.RegisterAll(registry, Safety);
            ShellModellingHandlers.RegisterAll(registry, Safety);
            StructureSitePlacementHandlers.RegisterAll(registry, Safety);
            EditAndBatchHandlers.RegisterAll(registry, Safety);
            FamilyCreationHandlers.RegisterAll(registry, Safety);
            FamilyConstraintAndAuditHandlers.RegisterAll(registry, Safety);
            MepHandlers.RegisterAll(registry, Safety);
            DocumentationHandlers.RegisterAll(registry, Safety);
            ScriptExecutionHandler.RegisterAll(registry, Safety);

            Queue = new CommandQueue(registry, DialogSuppressor, Logger);
            var extEvent = ExternalEvent.Create(Queue);
            Queue.AttachExternalEvent(extEvent);

            var ctrlApp = application.ControlledApplication;
            BridgeHost = new PipeBridgeHost(
                Queue,
                Safety,
                Logger,
                ctrlApp.VersionName,
                ctrlApp.VersionNumber,
                ctrlApp.VersionBuild);

            Safety.StateChanged += OnSafetyStateChanged;

            application.DialogBoxShowing += DialogSuppressor.OnDialogBoxShowing;
            application.ViewActivated += OnViewActivated;
            ctrlApp.DocumentOpened += OnDocumentOpened;
            ctrlApp.DocumentClosed += OnDocumentClosed;

            Ribbon = new RibbonController();
            Ribbon.Create(application, Safety, BridgeHost);

            BridgeHost.Start();
            Logger.WriteText(
                "addin",
                "INFO",
                $"VibeRevit.Addin started in {ctrlApp.VersionName} ({ctrlApp.VersionBuild}) on {RuntimeInformation.FrameworkDescription}, pipe={BridgeHost.PipeName}, mode={Safety.AccessMode}.");

            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            Logger?.WriteText("addin", "ERROR", $"VibeRevit.Addin OnStartup failed: {ex}");
            TaskDialog.Show("VibeRevit MCP v2", $"Startup failed: {ex.Message}");
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        try
        {
            if (DialogSuppressor is not null)
            {
                application.DialogBoxShowing -= DialogSuppressor.OnDialogBoxShowing;
            }
            application.ViewActivated -= OnViewActivated;
            application.ControlledApplication.DocumentOpened -= OnDocumentOpened;
            application.ControlledApplication.DocumentClosed -= OnDocumentClosed;

            if (Safety is not null)
            {
                Safety.StateChanged -= OnSafetyStateChanged;
            }

            BridgeHost?.Dispose();
            Logger?.WriteText("addin", "INFO", "VibeRevit.Addin shut down cleanly.");
        }
        catch
        {
            // Never throw on Revit shutdown.
        }
        return Result.Succeeded;
    }

    private void OnSafetyStateChanged()
    {
        if (Safety is not null && BridgeHost is not null)
        {
            Ribbon?.RefreshLabels(Safety, BridgeHost);
            BridgeHost.RefreshSessionFile(app: null, activeDocumentTitle: null);
        }
    }

    private void OnViewActivated(object? sender, ViewActivatedEventArgs e)
    {
        var doc = e.CurrentActiveView?.Document;
        BridgeHost?.RefreshSessionFile(doc?.Application, doc?.Title);
    }

    private void OnDocumentOpened(object? sender, DocumentOpenedEventArgs e)
    {
        BridgeHost?.RefreshSessionFile(e.Document?.Application, e.Document?.Title);
    }

    private void OnDocumentClosed(object? sender, DocumentClosedEventArgs e)
    {
        if (sender is Autodesk.Revit.ApplicationServices.Application app)
        {
            BridgeHost?.RefreshSessionFile(app, activeDocumentTitle: null);
        }
    }
}
