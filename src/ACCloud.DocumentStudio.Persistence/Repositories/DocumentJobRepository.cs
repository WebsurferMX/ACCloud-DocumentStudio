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

    public async Task<IReadOnlyList<DocumentJob>> ListRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        // El filtro global limita la consulta al workspace actual.
        return await _context.DocumentJobs
            .AsNoTracking()
            .OrderByDescending(j => j.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public void Add(DocumentJob job)
    {
        _context.DocumentJobs.Add(job);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid?> ClaimNextAsync(DateTime now, DateTime lockedUntil, int maxAttempts, CancellationToken cancellationToken = default)
    {
        // SKIP LOCKED: si otra instancia ya bloqueó el renglón, se toma el siguiente.
        // Un trabajo "Running" con el lease vencido se retoma (su instancia se cayó).
        var claimed = await _context.Database
            .SqlQuery<Guid>($"""
                UPDATE document_studio.document_jobs AS j
                SET status = 'Running',
                    started_at = COALESCE(j.started_at, {now}),
                    locked_until = {lockedUntil},
                    attempts = j.attempts + 1
                WHERE j.id = (
                    SELECT c.id FROM document_studio.document_jobs AS c
                    WHERE c.status = 'Queued'
                       OR (c.status = 'Running' AND c.locked_until < {now} AND c.attempts < {maxAttempts})
                    ORDER BY c.created_at
                    FOR UPDATE SKIP LOCKED
                    LIMIT 1)
                RETURNING j.id AS "Value"
                """)
            .ToListAsync(cancellationToken);

        return claimed.Count == 0 ? null : claimed[0];
    }

    public Task<int> CountQueuedAsync(CancellationToken cancellationToken = default)
    {
        return _context.DocumentJobs
            .IgnoreQueryFilters()
            .CountAsync(j => j.Status == DocumentJobStatus.Queued, cancellationToken);
    }

    public Task<int> FailAbandonedAsync(DateTime now, int maxAttempts, string error, CancellationToken cancellationToken = default)
    {
        return _context.DocumentJobs
            .IgnoreQueryFilters()
            .Where(j => j.Status == DocumentJobStatus.Running && j.LockedUntil < now && j.Attempts >= maxAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(j => j.Status, DocumentJobStatus.Failed)
                    .SetProperty(j => j.Error, error)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.Payload, (string?)null)
                    .SetProperty(j => j.LockedUntil, (DateTime?)null),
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
