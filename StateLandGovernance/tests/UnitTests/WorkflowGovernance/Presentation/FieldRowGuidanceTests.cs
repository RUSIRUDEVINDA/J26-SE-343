namespace StateLandGovernance.UnitTests.WorkflowGovernance.Presentation;

using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Presentation.Controllers;
using StateLandGovernance.WorkflowGovernance.Presentation.DTOs;
using Xunit;

/// <summary>
/// Batch 1: a short reason and one next action for each row of the 17-field list, and the
/// Retry Analysis language default. Both are computed from state the server already holds.
/// </summary>
public sealed class FieldRowGuidanceTests
{
    [Theory]
    [InlineData("Verified", "VERIFIED_IN_SNAPSHOT")]
    [InlineData("Confirmed", "OFFICER_CONFIRMED")]
    [InlineData("Corrected", "OFFICER_CORRECTED")]
    [InlineData("Unsupported", "OFFICER_UNSUPPORTED")]
    [InlineData("Rejected", "OFFICER_REJECTED")]
    public void Verified_and_officer_decisions_need_no_action(string status, string code)
    {
        var reason = FieldRowGuidance.For(status, "Completed", null);
        Assert.Equal(code, reason.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(reason.ReasonText));
        Assert.Null(reason.NextAction);
    }

    [Fact]
    public void Extracted_asks_the_officer_to_confirm_or_correct()
    {
        var reason = FieldRowGuidance.For("Extracted", "Completed", null);
        Assert.Equal("MACHINE_VALUE_GROUNDED", reason.ReasonCode);
        Assert.Equal("A value was found and its quote matches the document text.", reason.ReasonText);
        Assert.Equal("Confirm or correct it.", reason.NextAction);
    }

    [Fact]
    public void Ungrounded_says_the_quote_was_not_matched_and_asks_for_a_PDF_comparison()
    {
        var reason = FieldRowGuidance.For("Ungrounded", "Completed", null);
        Assert.Equal("QUOTE_NOT_MATCHED", reason.ReasonCode);
        Assert.Equal("A value was proposed but its quote could not be matched in the document text.", reason.ReasonText);
        Assert.Equal("Compare it with the PDF.", reason.NextAction);
    }

    [Fact]
    public void NoCandidate_says_nothing_was_found_and_offers_both_routes()
    {
        var reason = FieldRowGuidance.For("NoCandidate", "Completed", null);
        Assert.Equal("NO_VALUE_FOUND", reason.ReasonCode);
        Assert.Equal("The system found no value for this field.", reason.ReasonText);
        Assert.Equal("Find it in the PDF and record it, or ask the applicant.", reason.NextAction);
    }

    [Fact]
    public void Unavailable_after_a_failed_run_names_the_failure_code_and_asks_for_a_re_run()
    {
        var reason = FieldRowGuidance.For("Unavailable", "Failed", "OCR_TIMEOUT");
        Assert.Equal("ANALYSIS_FAILED", reason.ReasonCode);
        Assert.Equal("Reading the document failed (OCR_TIMEOUT).", reason.ReasonText);
        Assert.Equal("Re-run the analysis.", reason.NextAction);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Unavailable_after_a_failed_run_without_a_code_still_gives_a_reason(string? failureCode)
    {
        var reason = FieldRowGuidance.For("Unavailable", "Failed", failureCode);
        Assert.Equal("ANALYSIS_FAILED", reason.ReasonCode);
        Assert.Equal("Reading the document failed.", reason.ReasonText);
        Assert.Equal("Re-run the analysis.", reason.NextAction);
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Requested")]
    public void Unavailable_while_the_run_is_in_progress_asks_the_officer_to_wait_not_to_re_run(string runState)
    {
        var reason = FieldRowGuidance.For("Unavailable", runState, null);
        Assert.Equal("ANALYSIS_IN_PROGRESS", reason.ReasonCode);
        Assert.Equal("The document is still being read.", reason.ReasonText);
        Assert.Equal("Wait for it to finish, then refresh.", reason.NextAction);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Superseded")]
    public void Unavailable_with_no_finished_run_asks_for_a_re_run(string? runState)
    {
        var reason = FieldRowGuidance.For("Unavailable", runState, null);
        Assert.Equal("ANALYSIS_NOT_AVAILABLE", reason.ReasonCode);
        Assert.Equal("Re-run the analysis.", reason.NextAction);
    }

    [Fact]
    public void An_unrecognised_status_still_gets_a_reason_and_never_throws()
    {
        var reason = FieldRowGuidance.For("SomethingNew", null, null);
        Assert.Equal("STATUS_NOT_RECOGNISED", reason.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(reason.ReasonText));
        Assert.Equal("Open the PDF.", reason.NextAction);
    }

    [Fact]
    public void Every_status_the_inventory_can_produce_has_a_reason_and_none_leaks_a_field_value()
    {
        foreach (var status in new[] { "Verified", "Confirmed", "Corrected", "Unsupported", "Rejected",
                     "Extracted", "Ungrounded", "NoCandidate", "Unavailable" })
        {
            var reason = FieldRowGuidance.For(status, "Completed", null);
            Assert.False(string.IsNullOrWhiteSpace(reason.ReasonCode), status);
            Assert.False(string.IsNullOrWhiteSpace(reason.ReasonText), status);
            // The function has no access to a candidate or preferred value, so it cannot repeat one.
            Assert.DoesNotContain("LKR", reason.ReasonText);
        }
    }

    [Fact]
    public void The_row_dto_carries_the_three_guidance_fields_and_older_callers_still_compile_with_defaults()
    {
        var row = new CaseGovernedFieldRowDto("district", "District", "NoCandidate", null, null, null, null, null,
            null, null, null, null);
        Assert.Null(row.ReasonCode);
        Assert.Null(row.ReasonText);
        Assert.Null(row.NextAction);
        var withGuidance = row with { ReasonCode = "X", ReasonText = "Y", NextAction = "Z" };
        Assert.Equal(("X", "Y", "Z"), (withGuidance.ReasonCode, withGuidance.ReasonText, withGuidance.NextAction));
    }

    [Fact]
    public void Retry_Analysis_defaults_to_the_same_mixed_language_mode_as_the_intake_form()
    {
        Assert.Equal("sin+eng", CasesController.ReanalysisDefaultLanguageMode);
        var method = typeof(CasesController).GetMethod(nameof(CasesController.ReanalyzeVersion))!;
        var language = method.GetParameters().Single(p => p.Name == "languageMode");
        Assert.Equal("sin+eng", language.DefaultValue);
        // The provider default is unchanged, and the language parameter is still read from the query string.
        Assert.Equal("gemini", method.GetParameters().Single(p => p.Name == "semanticProvider").DefaultValue);
        Assert.NotNull(language.GetCustomAttribute<FromQueryAttribute>());
    }
}
