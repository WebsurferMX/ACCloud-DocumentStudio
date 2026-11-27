using ACCloud.DocumentStudio.Domain.Entities;

namespace ACCloud.DocumentStudio.Domain.Interfaces;

public interface IDocumentJobRepository
{
    Task<DocumentJob?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(DocumentJob job);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca como fallidos los trabajos en cola o en proceso creados antes de <paramref name="createdBefore"/>. Se usa al arrancar:
    /// la cola vive en memoria, así que esos trabajos ya no se van a procesar.
    /// </summary>
    Task<int> FailUnfinishedAsync(DateTime createdBefore, string error, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Borra los trabajos terminados antes de la fecha (retención). Devuelve cuántos borró.</summary>
    Task<int> DeleteFinishedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default);
}
