using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Revit.Safety;

namespace VibeRevit.Revit.Tx;

public sealed record TransactionOutcome<T>(
    T Value,
    bool Committed,
    bool DryRun,
    string UndoGroup,
    string DocumentTitle,
    IReadOnlyList<string> Warnings);

public static class TransactionRunner
{
    public static Document ResolveDocument(UIApplication uiApp, string? targetDoc)
    {
        var openDocs = uiApp.Application.Documents
            .Cast<Document>()
            .Where(d => !d.IsLinked)
            .ToList();

        if (openDocs.Count == 0)
        {
            throw new RevitCommandException(
                ErrorCodes.NoActiveDocument,
                "No Revit document is open.",
                suggestion: "Open a project (e.g., Home_ARC_mcp-test.rvt.rvt) in Revit and retry.");
        }

        if (string.IsNullOrWhiteSpace(targetDoc) ||
            string.Equals(targetDoc.Trim(), "active", StringComparison.OrdinalIgnoreCase))
        {
            var active = uiApp.ActiveUIDocument?.Document;
            if (active is not null && !active.IsLinked)
            {
                return active;
            }
            return openDocs[0];
        }

        var query = targetDoc.Trim();
        var exact = openDocs.FirstOrDefault(d =>
            string.Equals(d.Title, query, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileName(d.PathName), query, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileNameWithoutExtension(d.Title), query, StringComparison.OrdinalIgnoreCase));

        if (exact is not null)
        {
            return exact;
        }

        // Never fall back to a substring match when the caller explicitly named a protected production document
        // (e.g., passing "Home_ARC" must never silently redirect to "Home_ARC_mcp-test.rvt").
        var guard = new VibeRevit.Logic.DocumentGuard();
        if (!guard.IsProtectedDocument(query))
        {
            var partial = openDocs.FirstOrDefault(d =>
                d.Title.Contains(query, StringComparison.OrdinalIgnoreCase));

            if (partial is not null)
            {
                return partial;
            }
        }

        var openNames = string.Join(", ", openDocs.Select(d => $"'{d.Title}'"));
        throw new RevitCommandException(
            ErrorCodes.DocumentNotFound,
            $"Target document '{targetDoc}' is not open in Revit.",
            cause: $"Open documents: {openNames}.",
            suggestion: "Pass one of the open document titles or omit targetDocument to use the active document.");
    }

    public static TransactionOutcome<T> Run<T>(
        Document doc,
        string operationName,
        bool dryRun,
        Func<FailurePreprocessor, T> action)
    {
        if (doc.IsReadOnly)
        {
            throw new RevitCommandException(
                ErrorCodes.DocumentReadOnly,
                $"Document '{doc.Title}' is read-only.",
                suggestion: "Save a writable copy of the document before running write commands.");
        }

        if (doc.IsModifiable)
        {
            throw new RevitCommandException(
                ErrorCodes.EditModeBlocked,
                $"Document '{doc.Title}' already has an open transaction or edit scope.",
                suggestion: "Finish or cancel any active Revit edit/sketch mode or command, then retry.");
        }

        var groupName = operationName.StartsWith("MCP:", StringComparison.OrdinalIgnoreCase)
            ? operationName
            : $"MCP: {operationName}";

        var failures = new FailurePreprocessor();
        using var tg = new TransactionGroup(doc, groupName);

        try
        {
            var tgStatus = tg.Start();
            if (tgStatus != TransactionStatus.Started)
            {
                throw new RevitCommandException(
                    ErrorCodes.EditModeBlocked,
                    $"Could not start transaction group '{groupName}' (status: {tgStatus}).",
                    suggestion: "Check whether Revit is in sketch edit mode, group edit mode, or showing a dialog.");
            }
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
        {
            throw new RevitCommandException(
                ErrorCodes.EditModeBlocked,
                $"Revit refused to start a transaction in '{doc.Title}': {ex.Message}",
                cause: ex.Message,
                suggestion: "Finish or cancel any active sketch/family/group edit mode in Revit, then retry.",
                inner: ex);
        }

        try
        {
            using var tx = new Transaction(doc, groupName);
            var fho = tx.GetFailureHandlingOptions();
            fho.SetFailuresPreprocessor(failures);
            fho.SetClearAfterRollback(true);
            fho.SetDelayedMiniWarnings(false);
            tx.SetFailureHandlingOptions(fho);

            tx.Start();
            var value = action(failures);
            var commitStatus = tx.Commit();

            if (commitStatus != TransactionStatus.Committed)
            {
                tg.RollBack();
                var errDetail = failures.Errors.Count > 0
                    ? string.Join("; ", failures.Errors)
                    : $"Transaction ended with status {commitStatus}.";
                throw new RevitCommandException(
                    ErrorCodes.TransactionRolledBack,
                    $"Revit rolled back '{groupName}': {errDetail}",
                    cause: errDetail,
                    suggestion: "Check element coordinates, host geometry, and constraints, then retry.",
                    elementIds: failures.FailingElementIds.Count > 0 ? failures.FailingElementIds.Distinct().ToList() : null);
            }

            if (dryRun)
            {
                tg.RollBack();
                return new TransactionOutcome<T>(value, Committed: false, DryRun: true, groupName, doc.Title, failures.Warnings);
            }

            tg.Assimilate();
            return new TransactionOutcome<T>(value, Committed: true, DryRun: false, groupName, doc.Title, failures.Warnings);
        }
        catch
        {
            if (tg.HasStarted() && !tg.HasEnded())
            {
                try { tg.RollBack(); } catch { }
            }
            throw;
        }
    }
}
