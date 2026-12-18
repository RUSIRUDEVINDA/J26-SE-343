namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Entities;

public sealed class PostgresEvaluationRunStore(
    WorkflowGovernanceDbContext db,
    IAnalysisArtifactReader artifacts) : IEvaluationRunStore
{
    private static readonly HashSet<string> CriticalFields = new(StringComparer.OrdinalIgnoreCase)
    { "applicant_name", "project_title", "land_location", "district", "divisional_secretariat_division",
      "land_extent", "requested_lease_period", "proposed_land_use", "legal_statutory_basis" };

    public async Task<IReadOnlyList<EvaluationRunDto>> ListForCaseAsync(Guid caseId, CancellationToken ct = default) =>
        (await db.EvaluationRuns.AsNoTracking().Where(x => x.LeaseCaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<EvaluationRunDto?> GetAsync(Guid caseId, Guid evaluationRunId, CancellationToken ct = default)
    {
        var row = await db.EvaluationRuns.AsNoTracking()
            .SingleOrDefaultAsync(x => x.LeaseCaseId == caseId && x.Id == evaluationRunId, ct);
        return row is null ? null : ToDto(row);
    }

    public async Task<EvaluationRunDto> CreateAsync(Guid caseId, CreateEvaluationRunRequest request, Guid evaluator, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ReferenceDatasetId) || string.IsNullOrWhiteSpace(request.ReferenceDatasetVersion))
            throw new ArgumentException("An explicit reference dataset ID and version are required.");
        if ((request.ExpectedFields is null || request.ExpectedFields.Count == 0) && request.ReferenceText is null)
            throw new ArgumentException("Reference text or expected field values are required; evaluation cannot infer its own ground truth.");

        var source = await (from run in db.AnalysisRuns.AsNoTracking()
                            join analysis in db.DocumentAnalyses.AsNoTracking() on run.DocumentAnalysisId equals analysis.Id
                            join document in db.GovernedDocuments.AsNoTracking() on analysis.GovernedDocumentId equals document.Id
                            where run.Id == request.AnalysisRunId && document.LeaseCaseId == caseId
                            select new { Run = run, Analysis = analysis, Document = document }).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("The selected analysis run does not belong to this case.");
        if (!string.Equals(source.Run.State, "Completed", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(source.Run.ResultJson))
            throw new InvalidOperationException("Only a completed persisted analysis run can be evaluated.");

        var predictions = ParsePredictions(source.Run.ResultJson);
        var fields = EvaluateFields(request.ExpectedFields ?? new Dictionary<string, string>(), predictions);
        var metrics = BuildFieldMetrics(request.ExpectedFields, predictions, fields);

        var transcript = await artifacts.ReadAsync(
            $"analysis-artifacts/{source.Run.DocumentVersionId:D}/{source.Run.Id:D}/document-transcript.txt", ct);
        if (request.ReferenceText is not null && transcript.HasValue)
        {
            var actual = Encoding.UTF8.GetString(transcript.Value.Span);
            metrics["cer"] = RateMetric(EditDistance(request.ReferenceText, actual), Math.Max(1, request.ReferenceText.Length));
            var expectedWords = Words(request.ReferenceText); var actualWords = Words(actual);
            metrics["wer"] = RateMetric(EditDistance(expectedWords, actualWords), Math.Max(1, expectedWords.Length));
        }
        else
        {
            metrics["cer"] = NotEvaluated(); metrics["wer"] = NotEvaluated();
        }

        var pageCount = predictions.Values.Where(x => x.Page.HasValue).Select(x => x.Page!.Value).Distinct().Count();
        var row = new EvaluationRunEntity
        {
            Id = Guid.NewGuid(), LeaseCaseId = caseId, GovernedDocumentId = source.Document.Id,
            DocumentVersionId = source.Run.DocumentVersionId, DocumentAnalysisId = source.Analysis.Id,
            AnalysisRunId = source.Run.Id, SemanticProvider = source.Run.ModelProvider,
            SemanticModel = string.Join(" ", new[] { source.Run.ModelName, source.Run.ModelVersion }.Where(x => !string.IsNullOrWhiteSpace(x))),
            OcrEngine = string.IsNullOrWhiteSpace(request.OcrEngine) ? "Configured document-intelligence OCR" : request.OcrEngine.Trim(),
            ReferenceDatasetId = request.ReferenceDatasetId.Trim(), ReferenceDatasetVersion = request.ReferenceDatasetVersion.Trim(),
            CreatedAt = DateTime.UtcNow, CreatedBy = evaluator, Status = "Evaluated", EvaluatedPages = pageCount,
            MetricsJson = JsonSerializer.Serialize(metrics), FieldsJson = JsonSerializer.Serialize(fields)
        };
        db.EvaluationRuns.Add(row); await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    private sealed record Prediction(string Value, decimal? Confidence, int? Page, bool Grounded);

    private static Dictionary<string, Prediction> ParsePredictions(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, Prediction>(StringComparer.OrdinalIgnoreCase);
        if (!doc.RootElement.TryGetProperty("extractedFacts", out var facts)) return result;
        foreach (var fact in facts.EnumerateArray())
        {
            var key = fact.GetProperty("factCode").GetString(); var value = fact.GetProperty("factCanonicalValue").GetString();
            if (string.IsNullOrWhiteSpace(key) || value is null) continue;
            decimal? confidence = fact.TryGetProperty("confidenceScore", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDecimal() : null;
            int? page = fact.TryGetProperty("evidencePageNumber", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : null;
            var excerpt = fact.TryGetProperty("evidenceExcerpt", out var e) ? e.GetString() : null;
            result[key] = new(value, confidence, page, page.HasValue && !string.IsNullOrWhiteSpace(excerpt));
        }
        return result;
    }

    private static List<EvaluationFieldResultDto> EvaluateFields(IReadOnlyDictionary<string, string> expected, Dictionary<string, Prediction> predicted)
    {
        var keys = expected.Keys.Union(predicted.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        return keys.Select(key =>
        {
            expected.TryGetValue(key, out var exp); predicted.TryGetValue(key, out var pred);
            bool? exact = exp is null || pred is null ? null : exp == pred.Value;
            bool? normalized = exp is null || pred is null ? null : Normalize(exp) == Normalize(pred.Value);
            var status = exp is null ? "UnsupportedPrediction" : pred is null ? "Missing" : normalized == true ? "Correct" : "WrongValue";
            return new EvaluationFieldResultDto(key, exp, pred?.Value, exp is null ? null : Normalize(exp), pred is null ? null : Normalize(pred.Value),
                exact, normalized, pred?.Confidence, pred?.Page, pred?.Grounded, status,
                status == "UnsupportedPrediction" ? "Prediction is not present in the reference set." : status == "Missing" ? "Expected field was not predicted." : null);
        }).ToList();
    }

    private static Dictionary<string, EvaluationMetricDto> BuildFieldMetrics(IReadOnlyDictionary<string, string>? expected,
        Dictionary<string, Prediction> predicted, List<EvaluationFieldResultDto> fields)
    {
        var m = new Dictionary<string, EvaluationMetricDto>();
        if (expected is null || expected.Count == 0)
        {
            foreach (var key in new[] { "strictExactMatchAccuracy", "normalizedMatchAccuracy", "criticalFieldAccuracy", "fieldCoverage", "missingExpectedFieldRate" }) m[key] = NotEvaluated();
        }
        else
        {
            var expectedRows = fields.Where(x => x.ExpectedValue is not null).ToList();
            m["strictExactMatchAccuracy"] = Ratio(expectedRows.Count(x => x.ExactMatch == true), expectedRows.Count);
            m["normalizedMatchAccuracy"] = Ratio(expectedRows.Count(x => x.NormalizedMatch == true), expectedRows.Count);
            m["fieldCoverage"] = Ratio(expectedRows.Count(x => x.PredictedValue is not null), expectedRows.Count);
            m["missingExpectedFieldRate"] = Ratio(expectedRows.Count(x => x.PredictedValue is null), expectedRows.Count);
            var critical = expectedRows.Where(x => CriticalFields.Contains(x.FieldKey)).ToList();
            m["criticalFieldAccuracy"] = critical.Count == 0 ? NotEvaluated() : Ratio(critical.Count(x => x.NormalizedMatch == true), critical.Count);
        }
        m["groundedPredictionRate"] = predicted.Count == 0 ? NotEvaluated() : Ratio(predicted.Values.Count(x => x.Grounded), predicted.Count);
        m["unsupportedPredictionRate"] = predicted.Count == 0 ? NotEvaluated() : Ratio(fields.Count(x => x.Status == "UnsupportedPrediction" || x.PredictedValue is not null && x.Grounded == false), predicted.Count);
        return m;
    }

    private static EvaluationMetricDto Ratio(int numerator, int denominator) => new("Evaluated", denominator == 0 ? null : (decimal)numerator / denominator, numerator, denominator);
    private static EvaluationMetricDto RateMetric(int numerator, int denominator) => new("Evaluated", (decimal)numerator / denominator, numerator, denominator);
    private static EvaluationMetricDto NotEvaluated() => new("NotEvaluated", null);
    private static string Normalize(string value) => Regex.Replace(value.Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant(), @"\s+", " ");
    private static string[] Words(string value) => Regex.Split(value.Trim(), @"\s+").Where(x => x.Length > 0).ToArray();
    private static int EditDistance(string a, string b) => EditDistance(a.ToCharArray(), b.ToCharArray());
    private static int EditDistance<T>(T[] a, T[] b) where T : IEquatable<T>
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++) { var current = new int[b.Length + 1]; current[0] = i;
            for (var j = 1; j <= b.Length; j++) current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1].Equals(b[j - 1]) ? 0 : 1)); previous = current; }
        return previous[b.Length];
    }

    private static EvaluationRunDto ToDto(EvaluationRunEntity x) => new(x.Id, x.LeaseCaseId, x.GovernedDocumentId,
        x.DocumentVersionId, x.DocumentAnalysisId, x.AnalysisRunId, x.SemanticProvider, x.SemanticModel,
        x.OcrEngine, x.ReferenceDatasetId, x.ReferenceDatasetVersion, x.CreatedAt, x.CreatedBy, x.Status,
        x.EvaluatedPages, JsonSerializer.Deserialize<Dictionary<string, EvaluationMetricDto>>(x.MetricsJson)!,
        JsonSerializer.Deserialize<List<EvaluationFieldResultDto>>(x.FieldsJson)!);
}
