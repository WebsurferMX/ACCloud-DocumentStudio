using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ACCloud.DocumentStudio.Persistence.Repositories;

public sealed class DocumentJobRepository : IDocumentJobRepository
{
    private readonly DocumentStudioDbContext _context;

    public DocumentJobRepository(DocumentStudioDbContext context)
    {
        _context = context;
    }

    public Task<DocumentJob?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return _context.DocumentJobs.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
    }

    public void Add(DocumentJob job)
    {
        _context.DocumentJobs.Add(job);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    public Task<int> FailUnfinishedAsync(DateTime createdBefore, string error, DateTime now, CancellationToken cancellationToken = default)
    {
        return _context.DocumentJobs
            .Where(j => j.CreatedAt < createdBefore)
            .Where(j => j.Status == DocumentJobStatus.Queued || j.Status == DocumentJobStatus.Running)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(j => j.Status, DocumentJobStatus.Failed)
                    .SetProperty(j => j.Error, error)
                    .SetProperty(j => j.CompletedAt, now),
                cancellationToken);
    }

    public Task<int> DeleteFinishedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default)
    {
        // Tarea interna: sin filtro de workspace, aplica a todos.
        return _context.DocumentJobs
            .IgnoreQueryFilters()
            .Where(j => j.CompletedAt != null && j.CompletedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
