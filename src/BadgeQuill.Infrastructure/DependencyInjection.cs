using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Infrastructure.Dns;
using BadgeQuill.Infrastructure.Email;
using BadgeQuill.Infrastructure.Rendering;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Infrastructure.Storage;
using BadgeQuill.Infrastructure.Tenancy;
using BadgeQuill.Infrastructure.Time;
using BadgeQuill.Infrastructure.Workers;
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

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName));

        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName));

        services.AddOptions<CryptoOptions>()
            .Bind(configuration.GetSection(CryptoOptions.SectionName));

        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName));

        services.AddOptions<WorkerOptions>()
            .Bind(configuration.GetSection(WorkerOptions.SectionName));

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IIpHashService, HmacIpHashService>();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.AddSingleton<IDocumentCryptoService, DocumentCryptoService>();
        services.AddSingleton<IDocumentCodeGenerator, BrandDocumentCodeGenerator>();
        services.AddSingleton<IDnsVerificationService, DnsClientVerificationService>();
        services.AddSingleton<IPrivateFileStorageService, LocalPrivateFileStorageService>();
        services.AddSingleton<IBrandAssetStorageService, LocalBrandAssetStorageService>();
        services.AddSingleton<IDocumentRenderer, QuestPdfDocumentRenderer>();
        services.AddSingleton<IBatchJobQueue, ChannelBatchJobQueue>();

        services.AddScoped<IEmailService, DevLoggingEmailService>();
        services.AddScoped<IBatchCsvProcessor, BatchCsvProcessor>();
        services.AddScoped<IExpiryReminderProcessor, ExpiryReminderProcessor>();
        services.AddScoped<ITenantContext, AnonymousTenantContext>();

        services.AddHostedService<BatchProcessingWorker>();
        services.AddHostedService<ExpiryReminderWorker>();

        return services;
    }
}
