using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ACCloud.DocumentStudio.Persistence.Repositories;

public sealed class WorkspaceRepository : IWorkspaceRepository
{
    private readonly DocumentStudioDbContext _context;

    public WorkspaceRepository(DocumentStudioDbContext context)
    {
        _context = context;
    }

    public Task<Workspace?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => _context.Workspaces.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<Workspace> Items, int Total)> ListAsync(int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = _context.Workspaces.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(w => w.Name).ThenBy(w => w.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

        return (items, total);
    }

    public void Add(Workspace workspace) => _context.Workspaces.Add(workspace);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => _context.SaveChangesAsync(cancellationToken);
}

public sealed class ApiKeyRepository : IApiKeyRepository
{
    private readonly DocumentStudioDbContext _context;

    public ApiKeyRepository(DocumentStudioDbContext context)
    {
        _context = context;
    }

    public async Task<(ApiKey Key, Workspace Workspace)?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var found = await (
                from key in _context.ApiKeys
                join workspace in _context.Workspaces on key.WorkspaceId equals workspace.Id
                where key.Prefix == prefix
                select new { key, workspace })
            .FirstOrDefaultAsync(cancellationToken);

        return found is null ? null : (found.key, found.workspace);
    }

    public async Task<(ApiKey Key, Workspace Workspace)?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var found = await (
                from key in _context.ApiKeys
                join workspace in _context.Workspaces on key.WorkspaceId equals workspace.Id
                where key.Id == id
                select new { key, workspace })
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        return found is null ? null : (found.key, found.workspace);
    }

    public Task<ApiKey?> GetAsync(Guid workspaceId, Guid id, CancellationToken cancellationToken = default)
        => _context.ApiKeys.FirstOrDefaultAsync(k => k.WorkspaceId == workspaceId && k.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ApiKey>> ListAsync(Guid workspaceId, CancellationToken cancellationToken = default)
        => await _context.ApiKeys
            .AsNoTracking()
            .Where(k => k.WorkspaceId == workspaceId)
            .OrderByDescending(k => k.CreatedAt)
            .ToListAsync(cancellationToken);

    public void Add(ApiKey key) => _context.ApiKeys.Add(key);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => _context.SaveChangesAsync(cancellationToken);
}

