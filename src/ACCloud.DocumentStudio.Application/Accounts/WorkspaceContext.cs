using ACCloud.DocumentStudio.Domain.Interfaces;

namespace ACCloud.DocumentStudio.Application.Accounts;

/// <summary>
/// Workspace de la unidad de trabajo actual (una petición o un trabajo de la cola).
/// Lo fija la autenticación o el worker; se fija una sola vez por scope.
/// </summary>
public sealed class WorkspaceContext : IWorkspaceContext
{
    public Guid? WorkspaceId { get; private set; }

    public Guid? ApiKeyId { get; private set; }

    public void Set(Guid workspaceId, Guid? apiKeyId)
    {
        if (WorkspaceId is { } current && current != workspaceId)
        {
            throw new InvalidOperationException("El workspace de este scope ya se había fijado con otro valor.");
        }

        WorkspaceId = workspaceId;
        ApiKeyId = apiKeyId;
    }

    /// <summary>Workspace actual; falla si no hay (no debería pasar en endpoints autenticados).</summary>
    public static Guid Require(IWorkspaceContext context) =>
        context.WorkspaceId ?? throw new InvalidOperationException("No hay workspace en el contexto actual.");
}
