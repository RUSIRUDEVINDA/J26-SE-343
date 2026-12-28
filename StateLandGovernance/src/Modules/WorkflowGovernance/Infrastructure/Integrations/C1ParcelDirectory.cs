namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Integrations;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;

/// <summary>C3-owned check that a parcel id exists in C1. It calls C1's public parcel read endpoint, the same one screening uses,
/// and never reads C1 tables. A parcel that C1 returns under a different id is treated as not found.</summary>
public sealed class C1ParcelDirectory(HttpClient http, IOptions<CaseScreeningOptions> options) : IParcelDirectory
{
    public async Task<ParcelLookupResult> LookupAsync(Guid parcelId, CancellationToken ct = default)
    {
        try
        {
            var baseUri = new Uri(options.Value.C1BaseUrl.TrimEnd('/') + "/");
            using var response = await http.GetAsync(new Uri(baseUri, $"api/v1/land/parcels/{parcelId:D}"), ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return ParcelLookupResult.NotFound;
            if (!response.IsSuccessStatusCode) return ParcelLookupResult.Unavailable;
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
            return body.ValueKind == JsonValueKind.Object && body.TryGetProperty("id", out var id)
                && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var returned) && returned == parcelId
                ? ParcelLookupResult.Found : ParcelLookupResult.NotFound;
        }
        catch (HttpRequestException) { return ParcelLookupResult.Unavailable; }
        catch (JsonException) { return ParcelLookupResult.Unavailable; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return ParcelLookupResult.Unavailable; }
    }
}
