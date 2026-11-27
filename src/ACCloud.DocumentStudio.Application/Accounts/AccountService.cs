using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Contracts.Accounts;
using ACCloud.DocumentStudio.Contracts.Templates;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;
using ACCloud.DocumentStudio.Domain.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;

namespace ACCloud.DocumentStudio.Application.Accounts;

/// <summary>Operaciones de un workspace sobre sí mismo (con su propia API key).</summary>
public interface IAccountService
{
    Task<WorkspaceResponse> GetAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApiKeyResponse>> ListKeysAsync(CancellationToken cancellationToken = default);

    Task<CreatedApiKeyResponse> CreateKeyAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default);

    Task RevokeKeyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Revoca la key y crea otra con el mismo nombre.</summary>
    Task<CreatedApiKeyResponse> RegenerateKeyAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Administración de la plataforma (clave de administrador).</summary>
public interface IAdminService
{
    Task<CreatedWorkspaceResponse> CreateWorkspaceAsync(CreateWorkspaceRequest request, CancellationToken cancellationToken = default);

    Task<PagedResponse<WorkspaceResponse>> ListWorkspacesAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    Task<WorkspaceResponse> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<WorkspaceResponse> UpdateWorkspaceAsync(Guid id, UpdateWorkspaceRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApiKeyResponse>> ListKeysAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<CreatedApiKeyResponse> CreateKeyAsync(Guid workspaceId, CreateApiKeyRequest request, CancellationToken cancellationToken = default);
}

public sealed class AccountService : IAccountService, IAdminService
{
    public const int MaxPageSize = 100;
    public const int MaxActiveKeys = 20;

    private readonly IWorkspaceRepository _workspaces;
    private readonly IApiKeyRepository _keys;
    private readonly IWorkspaceContext _context;
    private readonly TimeProvider _clock;

    public AccountService(
        IWorkspaceRepository workspaces,
        IApiKeyRepository keys,
        IWorkspaceContext context,
        TimeProvider clock)
    {
        _workspaces = workspaces;
        _keys = keys;
        _context = context;
        _clock = clock;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private Guid CurrentWorkspace => WorkspaceContext.Require(_context);

    // ---- Workspace propio ----

    public Task<WorkspaceResponse> GetAsync(CancellationToken cancellationToken = default)
        => GetWorkspaceAsync(CurrentWorkspace, cancellationToken);

    public Task<IReadOnlyList<ApiKeyResponse>> ListKeysAsync(CancellationToken cancellationToken = default)
        => ListKeysAsync(CurrentWorkspace, cancellationToken);

    public Task<CreatedApiKeyResponse> CreateKeyAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default)
        => CreateKeyAsync(CurrentWorkspace, request, cancellationToken);

    public async Task RevokeKeyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var key = await LoadKeyAsync(id, cancellationToken);

        if (key.IsRevoked)
        {
            return;
        }

        var active = (await _keys.ListAsync(CurrentWorkspace, cancellationToken)).Count(k => !k.IsRevoked);

        if (active <= 1)
        {
            throw new DomainConflictException(
                "No se puede revocar la única API key activa: el workspace quedaría sin acceso. Crea otra primero o usa regenerate.");
        }

        key.Revoke(Now);
        await _keys.SaveChangesAsync(cancellationToken);
    }

    public async Task<CreatedApiKeyResponse> RegenerateKeyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var key = await LoadKeyAsync(id, cancellationToken);

        if (key.IsRevoked)
        {
            throw new DomainConflictException("La API key ya está revocada; crea una nueva.");
        }

        key.Revoke(Now);

        return await AddKeyAsync(CurrentWorkspace, key.Name, cancellationToken);
    }

    // ---- Administración ----

    public async Task<CreatedWorkspaceResponse> CreateWorkspaceAsync(CreateWorkspaceRequest request, CancellationToken cancellationToken = default)
    {
        var workspace = Workspace.Create(request.Name, Now);

        _workspaces.Add(workspace);
        var key = await AddKeyAsync(workspace.Id, string.IsNullOrWhiteSpace(request.ApiKeyName) ? "Principal" : request.ApiKeyName, cancellationToken);

        return new CreatedWorkspaceResponse { Workspace = ToResponse(workspace), ApiKey = key };
    }

    public async Task<PagedResponse<WorkspaceResponse>> ListWorkspacesAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var (items, total) = await _workspaces.ListAsync((page - 1) * pageSize, pageSize, cancellationToken);

        return new PagedResponse<WorkspaceResponse>
        {
            Items = items.Select(ToResponse).ToList(),
            Page = page,
            PageSize = pageSize,
            Total = total
        };
    }

    public async Task<WorkspaceResponse> GetWorkspaceAsync(Guid id, CancellationToken cancellationToken = default)
        => ToResponse(await LoadWorkspaceAsync(id, cancellationToken));

    public async Task<WorkspaceResponse> UpdateWorkspaceAsync(Guid id, UpdateWorkspaceRequest request, CancellationToken cancellationToken = default)
    {
        var workspace = await LoadWorkspaceAsync(id, cancellationToken);

        if (request.Name is not null)
        {
            workspace.Rename(request.Name, Now);
        }

        if (request.Status is not null)
        {
            if (!Enum.TryParse<WorkspaceStatus>(request.Status, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                throw new DocumentValidationException("status debe ser Active o Suspended.");
            }

            if (status == WorkspaceStatus.Active)
            {
                workspace.Activate(Now);
            }
            else
            {
                workspace.Suspend(Now);
            }
        }

        await _workspaces.SaveChangesAsync(cancellationToken);

        return ToResponse(workspace);
    }

    public async Task<IReadOnlyList<ApiKeyResponse>> ListKeysAsync(Guid workspaceId, CancellationToken cancellationToken = default)
        => (await _keys.ListAsync(workspaceId, cancellationToken)).Select(ToKey).ToList();

    public async Task<CreatedApiKeyResponse> CreateKeyAsync(Guid workspaceId, CreateApiKeyRequest request, CancellationToken cancellationToken = default)
    {
        await LoadWorkspaceAsync(workspaceId, cancellationToken);

        var active = (await _keys.ListAsync(workspaceId, cancellationToken)).Count(k => !k.IsRevoked);

        if (active >= MaxActiveKeys)
        {
            throw new DomainConflictException($"El workspace ya tiene {MaxActiveKeys} API keys activas; revoca alguna primero.");
        }

        return await AddKeyAsync(workspaceId, request.Name, cancellationToken);
    }

    // ---- Auxiliares ----

    private async Task<CreatedApiKeyResponse> AddKeyAsync(Guid workspaceId, string name, CancellationToken cancellationToken)
    {
        var (raw, prefix, hash) = ApiKeyFormat.Generate();
        var key = ApiKey.Create(workspaceId, name, prefix, hash, Now);

        _keys.Add(key);

        // Mismo DbContext: guarda también el workspace nuevo o la key revocada, si los hay.
        await _keys.SaveChangesAsync(cancellationToken);

        return new CreatedApiKeyResponse { ApiKey = ToKey(key), Key = raw };
    }

    private async Task<ApiKey> LoadKeyAsync(Guid id, CancellationToken cancellationToken)
        => await _keys.GetAsync(CurrentWorkspace, id, cancellationToken)
           ?? throw new NotFoundException($"La API key '{id}' no existe.");

    private async Task<Workspace> LoadWorkspaceAsync(Guid id, CancellationToken cancellationToken)
        => await _workspaces.GetAsync(id, cancellationToken)
           ?? throw new NotFoundException($"El workspace '{id}' no existe.");

    private static WorkspaceResponse ToResponse(Workspace workspace) => new()
    {
        Id = workspace.Id,
        Name = workspace.Name,
        Status = workspace.Status.ToString(),
        CreatedAt = workspace.CreatedAt,
        UpdatedAt = workspace.UpdatedAt
    };

    private static ApiKeyResponse ToKey(ApiKey key) => new()
    {
        Id = key.Id,
        Name = key.Name,
        Display = ApiKeyFormat.Display(key.Prefix),
        CreatedAt = key.CreatedAt,
        LastUsedAt = key.LastUsedAt,
        RevokedAt = key.RevokedAt
    };
}
