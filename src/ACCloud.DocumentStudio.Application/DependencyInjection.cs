using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Application.Templates;
using Microsoft.Extensions.DependencyInjection;
using ACCloud.DocumentStudio.Domain.Interfaces;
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
        services.AddOptions<AdminOptions>();
        services.AddScoped<WorkspaceContext>();
        services.AddScoped<IWorkspaceContext>(provider => provider.GetRequiredService<WorkspaceContext>());
        services.AddOptions<EditorOptions>();
        services.AddSingleton<EditorSessionTokens>();
        services.AddScoped<IEditorSessionService, EditorSessionService>();
        services.AddScoped<IApiKeyAuthenticator, ApiKeyAuthenticator>();
        services.AddScoped<AccountService>();
        services.AddScoped<IAccountService>(provider => provider.GetRequiredService<AccountService>());
        services.AddScoped<IAdminService>(provider => provider.GetRequiredService<AccountService>());
        services.AddScoped<ITemplateService, TemplateService>();
        services.AddScoped<IDocumentGenerator, DocumentGenerator>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IDocumentDelivery, DocumentDelivery>();
        services.AddScoped<IDocumentJobService, DocumentJobService>();
        services.AddScoped<DocumentJobProcessor>();

        return services;
    }
}
