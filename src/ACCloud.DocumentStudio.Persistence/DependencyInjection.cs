using System.Data.Common;
using ACCloud.DocumentStudio.Domain.Interfaces;
using ACCloud.DocumentStudio.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACCloud.DocumentStudio.Persistence;

public static class DependencyInjection
{
    public const string ConnectionStringName = "DocumentStudio";

    /// <summary>
    /// Registra EF Core con PostgreSQL. La cadena se lee de
    /// <c>ConnectionStrings:DocumentStudio</c>. Si falta, el DbContext se crea
    /// igual y el error (503) aparece al abrir la conexión, así que los
    /// endpoints que no tocan la base siguen funcionando aunque dependan de él.
    /// </summary>
    public static IServiceCollection AddDocumentStudioPersistence(this IServiceCollection services)
    {
        services.AddDbContext<DocumentStudioDbContext>((provider, options) =>
        {
            var connectionString = provider
                .GetRequiredService<IConfiguration>()
                .GetConnectionString(ConnectionStringName);

            var configured = !string.IsNullOrWhiteSpace(connectionString);

            options.UseNpgsql(
                configured ? connectionString : "Host=database-not-configured.invalid",
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", DocumentStudioDbContext.Schema));

            if (!configured)
            {
                options.AddInterceptors(NotConfiguredInterceptor.Instance);
            }
        });

        services.AddScoped<ITemplateRepository, TemplateRepository>();
        services.AddScoped<IDocumentJobRepository, DocumentJobRepository>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();

        return services;
    }

    /// <summary>Impide abrir la conexión cuando no hay cadena configurada.</summary>
    private sealed class NotConfiguredInterceptor : DbConnectionInterceptor
    {
        public static readonly NotConfiguredInterceptor Instance = new();

        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result) => throw new DatabaseNotConfiguredException();

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default) => throw new DatabaseNotConfiguredException();
    }
}
