using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SaludPass.Application.Interfaces;
using SaludPass.Application.Services;
using SaludPass.Infrastructure.Options;
using SaludPass.Infrastructure.Pdf;
using SaludPass.Infrastructure.Persistence;
using SaludPass.Infrastructure.Security;
using SaludPass.Infrastructure.Storage;

namespace SaludPass.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection(JwtOptions.SectionName);
        services.Configure<JwtOptions>(opts =>
        {
            opts.Issuer = jwtSection["Issuer"] ?? opts.Issuer;
            opts.Audience = jwtSection["Audience"] ?? opts.Audience;
            opts.SecretKey = jwtSection["SecretKey"] ?? opts.SecretKey;
            if (int.TryParse(jwtSection["AccessTokenMinutes"], out var accessMinutes))
                opts.AccessTokenMinutes = accessMinutes;
            if (int.TryParse(jwtSection["RefreshTokenDays"], out var refreshDays))
                opts.RefreshTokenDays = refreshDays;
        });

        var provider = configuration["Database:Provider"] ?? "Sqlite";
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("ConnectionStrings:DefaultConnection es requerido para PostgreSQL.");

            services.AddDbContext<SaludPassDbContext>(opts => opts.UseNpgsql(connectionString));
        }
        else
        {
            var sqliteCs = string.IsNullOrWhiteSpace(connectionString)
                ? "Data Source=saludpass_dev.db"
                : connectionString;
            services.AddDbContext<SaludPassDbContext>(opts => opts.UseSqlite(sqliteCs));
        }

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<SaludPassDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IPolicyRepository, PolicyRepository>();
        services.AddScoped<IClaimRepository, ClaimRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IDigitalCardTokenService, DigitalCardTokenService>();
        services.AddSingleton<IPrivateFileStorage, LocalPrivateFileStorage>();
        services.AddSingleton<IFileAccessTokenService, SignedFileAccessTokenService>();
        services.AddSingleton<IReceiptPdfGenerator, SimpleReceiptPdfGenerator>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPolicyService, PolicyService>();
        services.AddScoped<IClaimService, ClaimService>();
        services.AddScoped<IPaymentService, PaymentService>();

        return services;
    }
}
