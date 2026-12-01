using DataAnalysis.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DataAnalysis.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<DatasetAccess>();
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<DatasetService>();
        services.AddScoped<AnalysisService>();
        services.AddScoped<DashboardService>();
        return services;
    }
}
