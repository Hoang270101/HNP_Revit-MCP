using Autodesk.Revit.DB;

namespace VibeRevit.Revit.Tx;

/// <summary>
/// Suppresses Revit warnings inside MCP transactions and captures both warnings and errors
/// so modal dialogs never stall headless automation.
/// </summary>
public sealed class FailurePreprocessor : IFailuresPreprocessor
{
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
    public List<long> FailingElementIds { get; } = [];

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        var messages = failuresAccessor.GetFailureMessages();
        var hasBlockingError = false;

        foreach (var msg in messages)
        {
            var severity = msg.GetSeverity();
            var text = msg.GetDescriptionText();

            foreach (var id in msg.GetFailingElementIds())
            {
                if (id != ElementId.InvalidElementId)
                {
                    FailingElementIds.Add(id.Value);
                }
            }

            if (severity == FailureSeverity.Warning)
            {
                Warnings.Add(text);
                failuresAccessor.DeleteWarning(msg);
            }
            else if (severity == FailureSeverity.Error || severity == FailureSeverity.DocumentCorruption)
            {
                Errors.Add(text);
                hasBlockingError = true;
            }
        }

        return hasBlockingError
            ? FailureProcessingResult.ProceedWithRollBack
            : FailureProcessingResult.Continue;
    }
}
