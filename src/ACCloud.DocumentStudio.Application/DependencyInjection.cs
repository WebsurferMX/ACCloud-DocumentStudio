using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Application.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ACCloud.DocumentStudio.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddDocumentStudioApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<StorageOptions>();
        services.AddOptions<JobOptions>();
        services.AddOptions<WebhookOptions>();
        services.AddScoped<ITemplateService, TemplateService>();
        services.AddScoped<IDocumentGenerator, DocumentGenerator>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IDocumentDelivery, DocumentDelivery>();
        services.AddScoped<IDocumentJobService, DocumentJobService>();
        services.AddScoped<DocumentJobProcessor>();

        return services;
    }
}
