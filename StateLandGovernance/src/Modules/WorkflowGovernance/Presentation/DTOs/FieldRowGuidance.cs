namespace StateLandGovernance.WorkflowGovernance.Presentation.DTOs;

/// <summary>
/// One short reason and one next action for a row of the 17-field inventory.
/// Everything here is derived from state the server already holds (the row status, the analysis
/// run state and its failure code). It never reads, guesses or invents a field value.
/// </summary>
public sealed record FieldRowReason(string ReasonCode, string ReasonText, string? NextAction);

public static class FieldRowGuidance
{
    /// <param name="status">The row status chosen by the inventory builder.</param>
    /// <param name="runState">State of the analysis run the row was built from, or null when there is none.</param>
    /// <param name="failureCode">Failure code of that run, when it failed.</param>
    public static FieldRowReason For(string status, string? runState, string? failureCode)
    {
        switch (status)
        {
            case "Verified":
                return new("VERIFIED_IN_SNAPSHOT", "Saved in the verified facts.", null);
            case "Confirmed":
                return new("OFFICER_CONFIRMED", "Confirmed by an officer.", null);
            case "Corrected":
                return new("OFFICER_CORRECTED", "Corrected by an officer.", null);
            case "Unsupported":
                return new("OFFICER_UNSUPPORTED", "Marked unsupported by an officer.", null);
            case "Rejected":
                return new("OFFICER_REJECTED", "Rejected by an officer.", null);
            case "Extracted":
                return new("MACHINE_VALUE_GROUNDED", "A value was found and its quote matches the document text.",
                    "Confirm or correct it.");
            case "Ungrounded":
                return new("QUOTE_NOT_MATCHED",
                    "A value was proposed but its quote could not be matched in the document text.",
                    "Compare it with the PDF.");
            case "NoCandidate":
                return new("NO_VALUE_FOUND", "The system found no value for this field.",
                    "Find it in the PDF and record it, or ask the applicant.");
            case "Unavailable":
                return Unavailable(runState, failureCode);
            default:
                return new("STATUS_NOT_RECOGNISED", "No guidance is available for this status.", "Open the PDF.");
        }
    }

    private static FieldRowReason Unavailable(string? runState, string? failureCode)
    {
        if (string.Equals(runState, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            var code = string.IsNullOrWhiteSpace(failureCode) ? null : failureCode.Trim();
            return new("ANALYSIS_FAILED",
                code is null ? "Reading the document failed." : $"Reading the document failed ({code}).",
                "Re-run the analysis.");
        }
        if (string.Equals(runState, "Running", StringComparison.OrdinalIgnoreCase)
            || string.Equals(runState, "Requested", StringComparison.OrdinalIgnoreCase))
            return new("ANALYSIS_IN_PROGRESS", "The document is still being read.",
                "Wait for it to finish, then refresh.");
        return new("ANALYSIS_NOT_AVAILABLE", "No finished analysis is available for this document.",
            "Re-run the analysis.");
    }
}
