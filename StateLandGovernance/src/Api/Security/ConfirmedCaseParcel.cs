using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StateLandGovernance.Api.Security;

/// <summary>Status is Component 3's answer. ParcelId is set only for a confirmed link.</summary>
public sealed record ConfirmedParcelResult(HttpStatusCode Status, Guid? ParcelId);

/// <summary>
/// Reads the officer-confirmed parcel from Component 3's published endpoint with the caller's own token,
/// so Component 4 does not depend on Component 3's tables.
/// </summary>
public static class ConfirmedCaseParcel
{
    public static async Task<ConfirmedParcelResult> ReadAsync(
        IServiceProvider services, string? authorization, Guid caseId, CancellationToken cancellationToken)
    {
        var configuration = services.GetService<IConfiguration>();
        var baseUrl = (configuration?["CaseScreening:C3BaseUrl"] ?? configuration?["CaseScreening:C1BaseUrl"] ?? "http://localhost:5264").TrimEnd('/');
        var factory = services.GetService<IHttpClientFactory>();
        if (factory is null) return new(HttpStatusCode.ServiceUnavailable, null);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/workflow-governance/cases/{caseId:D}/parcel-link");
        if (!string.IsNullOrWhiteSpace(authorization)) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        try
        {
            using var response = await factory.CreateClient().SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return new(response.StatusCode, null);
            var state = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            // "active": null means nothing is confirmed. A response without the property is not that answer.
            if (state.ValueKind != JsonValueKind.Object || !state.TryGetProperty("active", out var active))
                return new(HttpStatusCode.ServiceUnavailable, null);
            if (active.ValueKind == JsonValueKind.Null) return new(HttpStatusCode.OK, null);
            return active.TryGetProperty("parcelId", out var id) && id.TryGetGuid(out var parcel)
                ? new(HttpStatusCode.OK, parcel)
                : new(HttpStatusCode.ServiceUnavailable, null);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new(HttpStatusCode.ServiceUnavailable, null);
        }
    }
}
