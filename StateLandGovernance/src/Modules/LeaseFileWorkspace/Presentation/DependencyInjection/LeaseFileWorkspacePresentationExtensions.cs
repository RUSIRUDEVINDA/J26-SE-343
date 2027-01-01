using Microsoft.Extensions.DependencyInjection;
using StateLandGovernance.LeaseFileWorkspace.Presentation.Filters;

namespace StateLandGovernance.LeaseFileWorkspace.Presentation.DependencyInjection;

public static class LeaseFileWorkspacePresentationExtensions
{
    public static IServiceCollection AddLeaseFileWorkspacePresentation(
        this IServiceCollection services)
    {
        services.AddScoped<LeaseFileWorkspaceAuthorizationFilter>();

        services.AddControllers()
            .AddApplicationPart(typeof(AssemblyReference).Assembly);

        return services;
    }
}