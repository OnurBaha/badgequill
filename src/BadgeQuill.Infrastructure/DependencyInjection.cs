using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Infrastructure.Tenancy;
using BadgeQuill.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BadgeQuill.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<BrandOptions>()
            .Bind(configuration.GetSection(BrandOptions.SectionName))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.BrandName))
                {
                    options.BrandName = BrandDefaults.BrandName;
                }

                if (string.IsNullOrWhiteSpace(options.CodePrefix))
                {
                    options.CodePrefix = BrandDefaults.CodePrefix;
                }

                if (string.IsNullOrWhiteSpace(options.VerifyBaseUrl))
                {
                    options.VerifyBaseUrl = BrandDefaults.VerifyBaseUrl;
                }

                if (string.IsNullOrWhiteSpace(options.DnsTxtPrefix))
                {
                    options.DnsTxtPrefix = BrandDefaults.DnsTxtPrefix;
                }

                if (string.IsNullOrWhiteSpace(options.SupportEmail))
                {
                    options.SupportEmail = BrandDefaults.SupportEmail;
                }

                if (string.IsNullOrWhiteSpace(options.StudioName))
                {
                    options.StudioName = BrandDefaults.StudioName;
                }
            });

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<ITenantContext, AnonymousTenantContext>();

        return services;
    }
}
