using ACCloud.DocumentStudio.Domain.Entities;

namespace ACCloud.DocumentStudio.Domain.Interfaces;

public interface IDocumentJobRepository
{
    Task<DocumentJob?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Trabajos más recientes del workspace actual, del más nuevo al más viejo.</summary>
    Task<IReadOnlyList<DocumentJob>> ListRecentAsync(int limit, CancellationToken cancellationToken = default);

    void Add(DocumentJob job);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Toma el siguiente trabajo pendiente (en cola, o en proceso con el lease vencido
    /// porque su instancia se cayó) y lo reserva hasta <paramref name="lockedUntil"/>.
    /// Varias instancias pueden llamarlo a la vez sin tomar el mismo trabajo.
    /// null si no hay ninguno.
    /// </summary>
    Task<Guid?> ClaimNextAsync(DateTime now, DateTime lockedUntil, int maxAttempts, CancellationToken cancellationToken = default);

    /// <summary>Trabajos en cola (para el límite de capacidad).</summary>
    Task<int> CountQueuedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca como fallidos los trabajos cuyo lease venció y ya se intentaron
    /// <paramref name="maxAttempts"/> veces (se interrumpen siempre).
    /// </summary>
    Task<int> FailAbandonedAsync(DateTime now, int maxAttempts, string error, CancellationToken cancellationToken = default);

    /// <summary>Borra los trabajos terminados antes de la fecha (retención). Devuelve cuántos borró.</summary>
    Task<int> DeleteFinishedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default);
}
