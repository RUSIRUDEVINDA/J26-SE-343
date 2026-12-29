using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;

namespace StateLandGovernance.LeaseFeasibility.Infrastructure.Services;

/// <summary>Calls the local English PaddleOCR worker; never falls back to another provider.</summary>
public sealed class PaddleFinancialDocumentBatchOcr : IFinancialDocumentBatchOcr
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly Uri _endpoint;
    private readonly HttpClient _client;

    public PaddleFinancialDocumentBatchOcr(IConfiguration configuration, HttpClient? client = null)
    {
        var endpoint = configuration["PaddleOcr:Endpoint"] ?? "http://127.0.0.1:8091/extract";
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Set PaddleOcr:Endpoint to the PaddleOCR worker extraction URL.");
        _endpoint = uri;
        _client = client ?? Client;
    }

    public async Task<FinancialBatchRead> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var body = new MultipartFormDataContent();
        using var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        body.Add(file, "file", "document");
        using var response = await _client.PostAsync(_endpoint, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new FinancialOcrOperationException($"PaddleOCR worker failed (HTTP {(int)response.StatusCode}). Check the worker and document readability; no other provider was used.");
        FinancialBatchRead? result;
        try { result = await response.Content.ReadFromJsonAsync<FinancialBatchRead>(cancellationToken: cancellationToken); }
        catch (System.Text.Json.JsonException)
        { throw new FinancialOcrOperationException("PaddleOCR worker returned invalid JSON extraction data."); }
        if (result == null || result.Pages == null || result.Tables == null || result.Text == null)
            throw new FinancialOcrOperationException("PaddleOCR worker returned invalid extraction data.");
        return result;
    }
}
