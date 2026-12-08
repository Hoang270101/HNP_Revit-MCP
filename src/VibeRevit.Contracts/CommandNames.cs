using System.Text.Json;
using System.Text.Json.Serialization;

namespace VibeRevit.Contracts;

public static class CommandNames
{
    // Phase 0: Spike & Jobs
    public const string Ping = "ping";
    public const string GetSessionInfo = "session.info";
    public const string GetProjectInfo = "project.info";
    public const string CreateWall = "wall.create";
    public const string UndoLastMcpGroup = "undo.last_group";
    public const string GetJobStatus = "job.status";
    public const string CancelJob = "job.cancel";

    // Phase 1A: Query & Discovery
    public const string QueryElements = "query.elements";
    public const string GetElement = "query.element";
    public const string ListLevels = "query.levels";
    public const string ListGrids = "query.grids";
    public const string ListViews = "query.views";
    public const string ListSheets = "query.sheets";
    public const string ListLinks = "query.links";
    public const string ListFamiliesTypes = "query.families_types";
    public const string GetSelection = "selection.get";
    public const string SetSelection = "selection.set";
    public const string GetModelSummary = "query.model_summary";

    // Phase 1B: Parameters & Shared Parameters
    public const string GetParameters = "params.get";
    public const string SetParameters = "params.set";
    public const string EnsureSharedParameters = "params.ensure_shared";
    public const string ApplyParameterTable = "params.apply_table";

    // Phase 1C: Materials & Finishes
    public const string ListMaterials = "materials.list";
    public const string UpsertMaterials = "materials.upsert";
    public const string ApplyFinishes = "finishes.apply";

    // Phase 1D: Quantities, Schedules & Project Metadata
    public const string QuantityTakeoff = "takeoff.quantities";
    public const string ListSchedules = "schedules.list";
    public const string ReadSchedule = "schedules.read";
    public const string CreateSchedule = "schedules.create";
    public const string ExportScheduleCsv = "schedules.export_csv";
    public const string GetPhases = "project.phases";
    public const string GetWorksets = "project.worksets";
    public const string GetProjectParameters = "project.parameters";

    // Phase 1E: Visual Capture & Exports
    public const string CaptureViewImage = "export.view_image";
    public const string ExportPdf = "export.pdf";
    public const string ExportDwg = "export.dwg";
    public const string ExportIfc = "export.ifc";

    // Phase 2: Model Checking & QA
    public const string CheckWarnings = "check.warnings";
    public const string CheckRooms = "check.rooms";
    public const string CheckDuplicates = "check.duplicates";
    public const string CheckClashes = "check.clashes";
    public const string CheckUnjoined = "check.unjoined";
    public const string CheckNaming = "check.naming";
    public const string CheckRequiredParams = "check.required_params";
    public const string CheckUnusedTypes = "check.unused_types";
    public const string CheckDoorWindowSchedule = "check.door_window_schedule";
    public const string CheckCeilingHeights = "check.ceiling_heights";
    public const string CheckMepConnectors = "check.mep_connectors";
    public const string CheckPipeSlope = "check.pipe_slope";
    public const string RunRulePack = "check.rule_pack";
    public const string AutoFix = "check.auto_fix";

    // Phase 3A: Datums & Architectural Shell
    public const string CreateLevels = "model.create_levels";
    public const string CreateGrids = "model.create_grids";
    public const string CreateWalls = "model.create_walls";
    public const string CreateFloors = "model.create_floors";
    public const string CreateCeilings = "model.create_ceilings";
    public const string CreateRoof = "model.create_roof";
    public const string CreateStair = "model.create_stair";
    public const string CreateRailing = "model.create_railing";
    public const string CreateOpening = "model.create_opening";

    // Phase 3B: Structure, Site, Rooms & Family Placement
    public const string CreateColumns = "model.create_columns";
    public const string CreateBeams = "model.create_beams";
    public const string CreateFoundations = "model.create_foundations";
    public const string CreateToposolid = "model.create_toposolid";
    public const string CreatePropertyLine = "model.create_property_line";
    public const string CreateRooms = "model.create_rooms";
    public const string PlaceFamilyInstance = "model.place_family_instance";

    // Phase 3C: Edit Operations, Zero-Shift Wall Fix & Batch
    public const string MoveElements = "edit.move";
    public const string CopyElements = "edit.copy";
    public const string RotateElements = "edit.rotate";
    public const string MirrorElements = "edit.mirror";
    public const string ArrayElements = "edit.array";
    public const string DeleteElements = "edit.delete";
    public const string JoinUnjoinElements = "edit.join_unjoin";
    public const string ChangeType = "edit.change_type";
    public const string FixWallFinishSide = "edit.fix_wall_finish_side";
    public const string BatchExecute = "model.batch_execute";

    // Phase 4: Family Creation (Family Editor) & Family Audit
    public const string FamilyListTemplates = "family.list_templates";
    public const string FamilyNewFromTemplate = "family.new_from_template";
    public const string FamilyAddReferencePlanes = "family.add_reference_planes";
    public const string FamilyAddParameters = "family.add_parameters";
    public const string FamilyCreateForm = "family.create_form";
    public const string FamilyAddDimension = "family.add_dimension";
    public const string FamilyAddAlignment = "family.add_alignment";
    public const string FamilySetTypes = "family.set_types";
    public const string FamilySetAppearance = "family.set_appearance";
    public const string FamilyAddMepConnector = "family.add_mep_connector";
    public const string FamilyFlexTest = "family.flex_test";
    public const string FamilyLoadIntoProject = "family.load_into_project";
    public const string FamilyAudit = "family.audit";

    // Phase 5A: MEP Systems & Routing
    public const string ListMepSystems = "mep.list_systems";
    public const string CreatePipes = "mep.create_pipes";
    public const string CreateDucts = "mep.create_ducts";
    public const string CreateConduits = "mep.create_conduits";
    public const string PlaceMepFixtures = "mep.place_fixtures";
    public const string ConnectMepElements = "mep.connect";

    // Phase 5B: Documentation (Views, Sheets, Tags, Dimensions, Annotations & Overrides)
    public const string CreateViews = "doc.create_views";
    public const string ConfigureView = "doc.configure_view";
    public const string CreateSheets = "doc.create_sheets";
    public const string PlaceViewsOnSheet = "doc.place_views_on_sheet";
    public const string TagElements = "doc.tag_elements";
    public const string AddDimensions = "doc.add_dimensions";
    public const string AddAnnotations = "doc.add_annotations";
    public const string SetViewOverrides = "doc.view_overrides";

    // Phase 5C: Optional Unsafe C# Script Escape Hatch
    public const string RunRevitScript = "script.run_csharp";
}

public static class ErrorCodes
{
    public const string BridgeUnavailable = "BRIDGE_UNAVAILABLE";
    public const string Timeout = "TIMEOUT";
    public const string Cancelled = "CANCELLED";
    public const string InvalidArguments = "INVALID_ARGUMENTS";
    public const string UnknownCommand = "UNKNOWN_COMMAND";
    public const string ReadOnlyMode = "READ_ONLY_MODE";
    public const string InsufficientWriteTier = "INSUFFICIENT_WRITE_TIER";
    public const string ProtectedDocumentBlocked = "PROTECTED_DOCUMENT_BLOCKED";
    public const string ConfirmationRequired = "CONFIRMATION_REQUIRED";
    public const string InvalidConfirmationToken = "INVALID_CONFIRMATION_TOKEN";
    public const string NoActiveDocument = "NO_ACTIVE_DOCUMENT";
    public const string DocumentNotFound = "DOCUMENT_NOT_FOUND";
    public const string DocumentReadOnly = "DOCUMENT_READ_ONLY";
    public const string NotFamilyDocument = "NOT_FAMILY_DOCUMENT";
    public const string EditModeBlocked = "EDIT_MODE_BLOCKED";
    public const string LevelNotFound = "LEVEL_NOT_FOUND";
    public const string TypeNotFound = "TYPE_NOT_FOUND";
    public const string TransactionRolledBack = "TRANSACTION_ROLLED_BACK";
    public const string UndoNotAvailable = "UNDO_NOT_AVAILABLE";
    public const string ScriptDisabled = "SCRIPT_DISABLED";
    public const string ScriptCompilationFailed = "SCRIPT_COMPILATION_FAILED";
    public const string ScriptRuntimeError = "SCRIPT_RUNTIME_ERROR";
    public const string InternalError = "INTERNAL_ERROR";
}

public static class VibeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static readonly JsonSerializerOptions IndentedOptions = new(Options)
    {
        WriteIndented = true
    };
}
