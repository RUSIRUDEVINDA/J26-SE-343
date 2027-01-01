namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>
/// Reads the C3-owned geography reference file (docs/configuration/geography/sri-lanka-admin-divisions.json) and turns it into the
/// province, district, Divisional Secretariat and Grama Niladhari data the area check uses. Nothing is invented: every name comes
/// from the file, and a file that is inconsistent with itself is rejected rather than repaired.
/// </summary>
public static class GeographyReference
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed record Gn(string Code, string Name, string? NameSi);
    private sealed record Ds(string Name, string? NameSi, string District, List<Gn>? GnDivisions);
    private sealed record District(string Name, string? NameSi, string Province);
    private sealed record Source(string Identifier, string Version, string Origin, string PackageLicence, string DataLicenceNote,
        string RetrievedOn, string ArtefactSha256, bool IsDevelopmentMock);
    private sealed record File(Source? Source, List<string>? Provinces, List<District>? Districts, List<Ds>? DsDivisions);

    public static RoutingGeography Parse(string json)
    {
        File file;
        try { file = JsonSerializer.Deserialize<File>(json, Web) ?? throw new ArgumentException("The geography reference file is empty."); }
        catch (JsonException ex) { throw new ArgumentException("The geography reference file is not valid JSON: " + ex.Message); }

        var source = file.Source ?? throw new ArgumentException("The geography reference file must record its source and version.");
        foreach (var (value, label) in new[] { (source.Identifier, "identifier"), (source.Version, "version"), (source.Origin, "origin"),
                     (source.PackageLicence, "licence"), (source.RetrievedOn, "retrieval date"), (source.ArtefactSha256, "artefact hash") })
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException($"The geography source needs a {label}.");

        var provinces = file.Provinces is { Count: > 0 } p ? p : throw new ArgumentException("The geography reference file has no provinces.");
        var districts = file.Districts is { Count: > 0 } d ? d : throw new ArgumentException("The geography reference file has no districts.");
        var divisions = file.DsDivisions is { Count: > 0 } s ? s : throw new ArgumentException("The geography reference file has no Divisional Secretariat divisions.");

        var districtProvince = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var districtAliases = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var district in districts)
        {
            if (string.IsNullOrWhiteSpace(district.Name)) throw new ArgumentException("A district has no name.");
            if (!provinces.Contains(district.Province, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"District '{district.Name}' names province '{district.Province}', which is not in the province list.");
            if (!districtProvince.TryAdd(district.Name, district.Province)) throw new ArgumentException($"District '{district.Name}' is listed twice.");
            if (!string.IsNullOrWhiteSpace(district.NameSi)) districtAliases[district.Name] = [district.NameSi!];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<RoutingDsDivision>();
        foreach (var division in divisions)
        {
            if (string.IsNullOrWhiteSpace(division.Name)) throw new ArgumentException("A Divisional Secretariat division has no name.");
            if (!districtProvince.ContainsKey(division.District))
                throw new ArgumentException($"Divisional Secretariat division '{division.Name}' names district '{division.District}', which is not in the district list.");
            if (!seen.Add(division.District + "|" + division.Name))
                throw new ArgumentException($"Divisional Secretariat division '{division.Name}' is listed twice in {division.District} district.");
            var gn = (division.GnDivisions ?? []).Where(g => !string.IsNullOrWhiteSpace(g.Name)).Select(g => g.Name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            result.Add(new(division.Name, string.IsNullOrWhiteSpace(division.NameSi) ? [] : [division.NameSi!], division.District, gn.Count == 0 ? null : gn));
        }
        return new(districtProvince, districtAliases, result,
            new GeographySource(source.Identifier, source.Version, source.Origin, source.PackageLicence, source.DataLicenceNote ?? "",
                source.RetrievedOn, source.ArtefactSha256, source.IsDevelopmentMock));
    }
}
