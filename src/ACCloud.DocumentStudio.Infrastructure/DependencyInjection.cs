using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Infrastructure.Accounts;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Infrastructure.Jobs;
using ACCloud.DocumentStudio.Infrastructure.Storage;
using ACCloud.DocumentStudio.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Almacenamiento de archivos, firma de URLs, cola de trabajos y webhooks.</summary>
    public static IServiceCollection AddDocumentStudioInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<JobOptions>(configuration.GetSection(JobOptions.SectionName));
        services.Configure<WebhookOptions>(configuration.GetSection(WebhookOptions.SectionName));
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));
        services.Configure<EditorOptions>(configuration.GetSection(EditorOptions.SectionName));
        services.AddHostedService<RetentionCleanupService>();

        // postgres: lo sirve cualquier instancia (scoped: usa el DbContext). local: disco, una instancia.
        if (string.Equals(configuration.GetSection(StorageOptions.SectionName)["Provider"], "local", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IFileStorage, LocalFileStorage>();
        }
        else
        {
            services.AddScoped<IFileStorage, PostgresFileStorage>();
        }

        services.AddSingleton<IFileUrlSigner, HmacFileUrlSigner>();
        services.AddHostedService<ExpiredFileCleanupService>();

        services.AddSingleton<DocumentJobSignal>();
        services.AddSingleton<IDocumentJobSignal>(provider => provider.GetRequiredService<DocumentJobSignal>());
        services.AddHostedService<DocumentJobWorker>();

        services.AddHttpClient(HttpWebhookSender.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(provider =>
                SafeNetworkHandler.Create(provider.GetRequiredService<IOptions<WebhookOptions>>().Value.AllowPrivateNetworks));
        services.AddSingleton<IWebhookSender, HttpWebhookSender>();

        return services;
    }
}
