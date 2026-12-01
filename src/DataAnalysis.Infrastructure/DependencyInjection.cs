using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using DataAnalysis.Infrastructure.Analysis;
using DataAnalysis.Infrastructure.Files;
using DataAnalysis.Infrastructure.Persistence;
using DataAnalysis.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DataAnalysis.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("DefaultConnection")));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddOptions<JwtOptions>()
            .Bind(config.GetSection("Jwt"))
            .Validate(o => !string.IsNullOrEmpty(o.Key) && o.Key.Length >= 32,
                "Jwt:Key must be set and at least 32 characters long.")
            .ValidateOnStart();
        services.Configure<StorageOptions>(config.GetSection("Storage"));
        services.Configure<AnalysisClientOptions>(config.GetSection("AnalysisService"));

        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IFileValidator, FileValidator>();

        services.AddSingleton<AnalysisQueue>();
        services.AddSingleton<IAnalysisQueue>(sp => sp.GetRequiredService<AnalysisQueue>());
        services.AddHostedService<AnalysisWorker>();

        services.AddHttpClient<IAnalysisClient, PythonAnalysisClient>((sp, client) =>
        {
            var o = sp.GetRequiredService<IOptions<AnalysisClientOptions>>().Value;
            client.BaseAddress = new Uri(o.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
            if (!string.IsNullOrEmpty(o.ApiKey))
                client.DefaultRequestHeaders.Add("X-API-Key", o.ApiKey);
        });

        return services;
    }

    /// <summary>
    /// Creates the schema if missing and seeds the first admin from Seed:AdminEmail / Seed:AdminPassword.
    /// For production, replace EnsureCreated with EF migrations (see README).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;

        var db = sp.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();

        var config = sp.GetRequiredService<IConfiguration>();
        var email = config["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;
        if (await db.Users.AnyAsync(u => u.Email == email)) return;

        var hasher = sp.GetRequiredService<IPasswordHasher>();
        db.Users.Add(new User
        {
            Email = email,
            FullName = "Administrator",
            PasswordHash = hasher.Hash(password),
            Role = UserRole.Admin
        });
        await db.SaveChangesAsync();
    }
}
