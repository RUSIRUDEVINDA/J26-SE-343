using Microsoft.EntityFrameworkCore;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

public static class LeaseFileWorkspaceSeeder
{
    public static async Task SeedAsync(
        LeaseFileWorkspaceDbContext db,
        CancellationToken cancellationToken = default)
    {
        if (await db.LeaseFiles.AnyAsync(cancellationToken))
        {
            return;
        }

        foreach (var seed in SeedData())
        {
            db.LeaseFiles.Add(seed.File);
            foreach (var clearance in seed.Clearances)
            {
                db.LeaseFileClearances.Add(clearance);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static IEnumerable<(LeaseFileEntity File, List<LeaseFileClearanceEntity> Clearances)>
        SeedData()
    {
        yield return Build(
            "LF-2024-001",
            "Nimal Perera",
            "LF/WS/COL/1182",
            "Colombo",
            "Kolonnawa",
            "Wadulla",
            "199512345678",
            "DS/44",
            "2024",
            "PR/210",
            "2024",
            "LF/1182",
            "2024",
            "Residential",
            "lineAgencyConsents",
            false,
            true,
            [
                "request-letter",
                "plc-form-01",
                "appendix-17",
                "tax-affidavit-2009-5",
                "nic-copy",
                "gn-certificate",
                "plan-sketch",
                "reg-197-note",
                "circular-2008-04",
            ],
            [
                ("ds", "ds-1", "DS/44/2024", "Field verification — state land availability confirmed", 0),
                ("ds", "ds-2", "DS/44/2024-A", "Intake checklist and plan on file", 1),
                ("other", "ag-ps", "PS/KOL/12/2024", "Pradeshiya Sabha concurrence", 0),
            ]);

        yield return Build(
            "LF-2024-002",
            "Green Harvest Pvt Ltd",
            "LF/WS/GAM/0901",
            "Gampaha",
            "Negombo",
            "Kochchikade",
            "PV00234567",
            "DS/12",
            "2023",
            "PR/088",
            "2023",
            "LF/0901",
            "2023",
            "Agricultural",
            "provincialLandCommissioner",
            false,
            null,
            [
                "request-letter",
                "plc-form-01",
                "appendix-17",
                "appendix-18-19",
                "status-report",
                "reg-198-note",
                "plan-sketch",
            ],
            [
                ("ds", "ds-1", "DS/12/2023", "DS recommendation forwarded to District Secretariat", 0),
                ("plc", "plc-1", "PLC/GAM/REC/0901", "Preliminary approval — recommend to LCGD", 0),
                ("other", "ag-cea", "CEA/CLEAR/88", "Environmental clearance", 0),
                ("other", "ag-survey", "SUR/VAL/901", "Survey identification completed", 1),
            ]);

        yield return Build(
            "LF-2025-003",
            "City Retail Holdings",
            "LF/WS/COL/2204",
            "Colombo",
            "Thimbirigasyaya",
            "Kotikawatta",
            "PV00998877",
            "DS/07",
            "2025",
            "PR/301",
            "2025",
            "LF/2204",
            "2025",
            "Commercial",
            "ministerApproval",
            true,
            null,
            [
                "request-letter",
                "plc-form-01",
                "appendix-17",
                "appendix-18-19",
                "status-report",
                "reg-198-note",
                "tax-affidavit-2009-5",
                "institutional-consent",
            ],
            [
                ("ds", "ds-1", "DS/07/2025", "DS recommendation — extent exceeds 5 acres", 0),
                ("plc", "plc-1", "PLC/COL/REC/2204", "Recommendation to LCGD with ministry route", 0),
                ("lcgd", "lcgd-1", "LCGD/APP/2204", "LCGD approval — referred for Minister concurrence", 0),
                ("other", "ag-uda", "UDA/CONC/2204", "UDA concurrence for commercial use", 0),
                ("other", "ag-cea", "CEA/CLEAR/2204", "Environmental clearance", 1),
            ]);

        yield return Build(
            "LF-2024-004",
            "Ayesha Fernando",
            "LF/WS/KAL/0333",
            "Kalutara",
            "Panadura",
            "Kochchikade",
            "198876543210",
            "DS/19",
            "2024",
            "PR/144",
            "2024",
            "LF/0333",
            "2024",
            "Residential",
            "dsIntake",
            false,
            false,
            ["request-letter", "plc-form-01"],
            [
                ("ds", "ds-1", "DS/19/2024", "Application registered — pending completeness review", 0),
            ]);
    }

    private static (LeaseFileEntity File, List<LeaseFileClearanceEntity> Clearances) Build(
        string id,
        string name,
        string leadFileNo,
        string district,
        string ds,
        string gn,
        string idNo,
        string dsFileNo,
        string dsFileYear,
        string provFileNo,
        string provFileYear,
        string leadDetail,
        string leadYear,
        string purpose,
        string procedureStage,
        bool minister,
        bool? kachchary,
        IReadOnlyList<string> intakeIds,
        IReadOnlyList<(string panel, string externalId, string reference, string summary, int sort)> rows)
    {
        var file = new LeaseFileEntity
        {
            Id = id,
            Name = name,
            LeadFileNo = leadFileNo,
            District = district,
            DivisionalSecretariat = ds,
            GnDivision = gn,
            IdNo = idNo,
            DsFileNo = dsFileNo,
            DsFileYear = dsFileYear,
            ProvFileNo = provFileNo,
            ProvFileYear = provFileYear,
            LeadFileNoDetail = leadDetail,
            LeadFileYear = leadYear,
            Purpose = purpose,
            ProcedureStage = procedureStage,
            RequiresMinisterApproval = minister,
            KachcharyQualified = kachchary,
            DefaultIntakeCheckedIdsJson = LeaseFileWorkspaceJson.WriteStringList(intakeIds),
        };

        var clearances = rows
            .Select(row => new LeaseFileClearanceEntity
            {
                Id = Guid.NewGuid(),
                LeaseFileId = id,
                Panel = row.panel,
                ExternalId = row.externalId,
                Reference = row.reference,
                Summary = row.summary,
                SortOrder = row.sort,
            })
            .ToList();

        return (file, clearances);
    }
}