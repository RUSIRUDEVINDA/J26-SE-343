namespace StateLandGovernance.Api.Security;

// Fictional Development identities only. No case IDs, assignments or capabilities.
public static class DemoAccountProfiles
{
    public const string Password = "password";
    public static Dictionary<string,string?>[] Create() =>
    [
        new() { ["Username"] = "applicant", ["DisplayName"] = "Applicant", ["DisplayRole"] = "Applicant", ["ActorId"] = "8ceaeb44-c735-403b-a226-b514f27287fb", ["TokenRole"] = "Applicant", ["Institution"] = null, ["Home"] = "/workflow-governance/applicant/cases" },
        new() { ["Username"] = "ds", ["DisplayName"] = "Ds", ["DisplayRole"] = "Coordinating / DS officer", ["ActorId"] = "44fe5f4d-c935-531d-9097-2f1a14bdada8", ["TokenRole"] = "Officer", ["Institution"] = "DS", ["Home"] = "/workflow-governance/cases" },
        new() { ["Username"] = "external", ["DisplayName"] = "External", ["DisplayRole"] = "External institutional reviewer", ["ActorId"] = "b59cda29-04ea-5ffd-8ea8-7ab01d977351", ["TokenRole"] = "Officer", ["Institution"] = "DEVELOPMENT_EXTERNAL", ["Home"] = "/workflow-governance/my-requests" },
        new() { ["Username"] = "provincial", ["DisplayName"] = "Provincial", ["DisplayRole"] = "Provincial reviewer", ["ActorId"] = "8c2a9a40-6d99-59a5-a2df-f263b687a25b", ["TokenRole"] = "Officer", ["Institution"] = "PROVINCIAL_LC", ["Home"] = "/workflow-governance/my-requests" },
        new() { ["Username"] = "interprovincial", ["DisplayName"] = "Interprovincial", ["DisplayRole"] = "Inter-provincial reviewer", ["ActorId"] = "f7f7ff41-a4eb-5349-8fff-f5015264f776", ["TokenRole"] = "Officer", ["Institution"] = "INTER_PROVINCIAL_LC", ["Home"] = "/workflow-governance/my-requests" },
        new() { ["Username"] = "commissioner", ["DisplayName"] = "Commissioner", ["DisplayRole"] = "Land Commissioner", ["ActorId"] = "0ab669fe-d0ab-5695-ad55-10f6b3b5aab3", ["TokenRole"] = "Officer", ["Institution"] = "COMMISSIONER", ["Home"] = "/workflow-governance/my-requests" },
        new() { ["Username"] = "research", ["DisplayName"] = "Research", ["DisplayRole"] = "Synthetic screening research only", ["ActorId"] = "d11b53f4-c656-5f5e-9791-969a658813ac", ["TokenRole"] = "Officer", ["Institution"] = "DEVELOPMENT_RESEARCH", ["Home"] = "/component-04" },
        new() { ["Username"] = "survey", ["DisplayName"] = "Survey", ["DisplayRole"] = "Survey Department reviewer", ["ActorId"] = "b687dcf7-1b18-5c0a-a8e4-99084c27e2e4", ["TokenRole"] = "Officer", ["Institution"] = "SURVEY_DEPARTMENT", ["Home"] = "/workflow-governance/inbox" },
        new() { ["Username"] = "valuation", ["DisplayName"] = "Valuation", ["DisplayRole"] = "Valuation Department reviewer", ["ActorId"] = "c4bffd89-0ad8-5ae5-a4db-47b96d66ec33", ["TokenRole"] = "Officer", ["Institution"] = "VALUATION_DEPARTMENT", ["Home"] = "/workflow-governance/inbox" },
        new() { ["Username"] = "ministry", ["DisplayName"] = "Ministry", ["DisplayRole"] = "Ministry of Lands reviewer", ["ActorId"] = "fc096bab-3691-523e-990f-5c2032b8a182", ["TokenRole"] = "Officer", ["Institution"] = "MINISTRY_OF_LANDS", ["Home"] = "/workflow-governance/inbox" },
        new() { ["Username"] = "minister", ["DisplayName"] = "Minister", ["DisplayRole"] = "Minister of Lands", ["ActorId"] = "ac6d64dc-4782-5cdc-a076-1ebd93709942", ["TokenRole"] = "Officer", ["Institution"] = "MINISTER_OF_LANDS", ["Home"] = "/workflow-governance/inbox" },
        new() { ["Username"] = "cabinet", ["DisplayName"] = "Cabinet", ["DisplayRole"] = "Cabinet of Ministers", ["ActorId"] = "d0c86402-e526-559f-8ee8-35bd4e161887", ["TokenRole"] = "Officer", ["Institution"] = "CABINET_OF_MINISTERS", ["Home"] = "/workflow-governance/inbox" },
        new() { ["Username"] = "reviewtest", ["DisplayName"] = "Reviewtest", ["DisplayRole"] = "Synthetic review test officer", ["ActorId"] = "de4c0000-0000-4000-8000-000000000025", ["TokenRole"] = "Officer", ["Institution"] = "DS", ["Home"] = "/workflow-governance/cases" },
        new() { ["Username"] = "reviewapplicant", ["DisplayName"] = "Reviewapplicant", ["DisplayRole"] = "Synthetic review test applicant", ["ActorId"] = "de4c0000-0000-4000-8000-000000000026", ["TokenRole"] = "Applicant", ["Institution"] = null, ["Home"] = "/workflow-governance/applicant/cases" }
    ];
}
