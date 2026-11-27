using ACCloud.DocumentStudio.Domain.Entities;

namespace ACCloud.DocumentStudio.Domain.Interfaces;

/// <summary>
/// Workspace de la petición o del trabajo en curso. Persistence lo usa como
/// filtro global: con un workspace fijado, las consultas solo ven sus datos.
/// null = sin filtro (administración y tareas internas).
/// </summary>
public interface IWorkspaceContext
{
    Guid? WorkspaceId { get; }

    Guid? ApiKeyId { get; }
}

public interface IWorkspaceRepository
{
    Task<Workspace?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Workspace> Items, int Total)> ListAsync(int skip, int take, CancellationToken cancellationToken = default);

    void Add(Workspace workspace);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IApiKeyRepository
{
    /// <summary>Busca por prefijo sin filtro de workspace (se usa al autenticar).</summary>
    Task<(ApiKey Key, Workspace Workspace)?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken = default);

    /// <summary>Busca por id sin filtro de workspace (se usa al validar sesiones del editor).</summary>
    Task<(ApiKey Key, Workspace Workspace)?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiKey?> GetAsync(Guid workspaceId, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApiKey>> ListAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    void Add(ApiKey key);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

