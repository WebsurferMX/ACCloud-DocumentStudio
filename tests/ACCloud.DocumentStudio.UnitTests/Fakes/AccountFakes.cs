using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Domain.Entities;

namespace ACCloud.DocumentStudio.UnitTests.Fakes;

/// <summary>Contexto de workspace para probar servicios sin autenticación real.</summary>
internal static class TestAccounts
{
    public static WorkspaceContext Context(Guid? workspaceId = null)
    {
        var context = new WorkspaceContext();
        context.Set(workspaceId ?? Workspace.DefaultId, Guid.NewGuid());
        return context;
    }
}

/// <summary>Autenticador que acepta una sola key fija (para la API en memoria sin base).</summary>
internal sealed class FixedKeyAuthenticator : IApiKeyAuthenticator
{
    public const string Key = "dsk_pruebas000000_clave-fija-para-pruebas-de-la-api-en-memoria0";

    public static readonly Guid WorkspaceId = new("11111111-1111-1111-1111-111111111111");

    public Task<ApiKeyIdentity?> AuthenticateAsync(string? key, CancellationToken cancellationToken = default)
        => Task.FromResult(key == Key ? new ApiKeyIdentity(WorkspaceId, Guid.Empty, WorkspaceActive: true) : null);
}
