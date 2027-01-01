namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

public sealed class LeaseFileEntity
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string LeadFileNo { get; set; } = "";

    public string District { get; set; } = "";

    public string DivisionalSecretariat { get; set; } = "";

    public string GnDivision { get; set; } = "";

    public string IdNo { get; set; } = "";

    public string DsFileNo { get; set; } = "";

    public string DsFileYear { get; set; } = "";

    public string ProvFileNo { get; set; } = "";

    public string ProvFileYear { get; set; } = "";

    public string LeadFileNoDetail { get; set; } = "";

    public string LeadFileYear { get; set; } = "";

    public string Purpose { get; set; } = "";

    public string ProcedureStage { get; set; } = "";

    public bool RequiresMinisterApproval { get; set; }

    public bool? KachcharyQualified { get; set; }

  public string DefaultIntakeCheckedIdsJson { get; set; } = "[]";

    public ICollection<LeaseFileClearanceEntity> Clearances { get; set; } =
        new List<LeaseFileClearanceEntity>();
}