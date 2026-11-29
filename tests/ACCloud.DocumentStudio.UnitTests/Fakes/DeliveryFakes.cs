using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Interfaces;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ACCloud.DocumentStudio.UnitTests.Fakes;

internal sealed class InMemoryDocumentJobRepository : IDocumentJobRepository
{
    public Dictionary<Guid, DocumentJob> Jobs { get; } = new();

    public Task<DocumentJob?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Jobs.GetValueOrDefault(id));

    public Task<IReadOnlyList<DocumentJob>> ListRecentAsync(int limit, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<DocumentJob>>(Jobs.Values.OrderByDescending(j => j.CreatedAt).Take(limit).ToList());

    public void Add(DocumentJob job) => Jobs[job.Id] = job;

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<Guid?> ClaimNextAsync(DateTime now, DateTime lockedUntil, int maxAttempts, CancellationToken cancellationToken = default)
    {
        // Misma regla que el UPDATE de PostgreSQL: en cola, o en proceso con lease vencido.
        var next = Jobs.Values
            .Where(j => j.Status == DocumentJobStatus.Queued
                        || (j.Status == DocumentJobStatus.Running && j.LockedUntil < now && j.Attempts < maxAttempts))
            .OrderBy(j => j.CreatedAt)
            .FirstOrDefault();

        next?.MarkRunning(now, lockedUntil);
        return Task.FromResult(next?.Id);
    }

    public Task<int> CountQueuedAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Jobs.Values.Count(j => j.Status == DocumentJobStatus.Queued));

    public Task<int> FailAbandonedAsync(DateTime now, int maxAttempts, string error, CancellationToken cancellationToken = default)
    {
        var abandoned = Jobs.Values.Where(j => j.Status == DocumentJobStatus.Running && j.LockedUntil < now && j.Attempts >= maxAttempts).ToList();
        abandoned.ForEach(j => j.MarkFailed(error, now));
        return Task.FromResult(abandoned.Count);
    }

    public Task<int> DeleteFinishedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default)
    {
        var old = Jobs.Values.Where(j => j.CompletedAt < cutoff).Select(j => j.Id).ToList();
        old.ForEach(id => Jobs.Remove(id));
        return Task.FromResult(old.Count);
    }
}

internal sealed class RecordingWebhookSender : IWebhookSender
{
    public List<(string Url, string Event, string Body)> Sent { get; } = new();

    public WebhookDeliveryResult Result { get; set; } = new(true, 1, null);

    public Task<WebhookDeliveryResult> SendAsync(string url, string eventName, string jsonBody, CancellationToken cancellationToken = default)
    {
        Sent.Add((url, eventName, jsonBody));
        return Task.FromResult(Result);
    }
}

internal sealed class RecordingJobSignal : IDocumentJobSignal
{
    public int Notifications { get; private set; }

    public void Notify() => Notifications++;
}

internal sealed class TestHostEnvironment : IHostEnvironment
{
    public TestHostEnvironment(string contentRoot)
    {
        ContentRootPath = contentRoot;
        ContentRootFileProvider = new NullFileProvider();
    }

    public string EnvironmentName { get; set; } = "Testing";

    public string ApplicationName { get; set; } = "Tests";

    public string ContentRootPath { get; set; }

    public IFileProvider ContentRootFileProvider { get; set; }
}

/// <summary>Reloj que se adelanta a mano.</summary>
internal sealed class ManualClock : TimeProvider
{
    public ManualClock(DateTimeOffset now) => Now = now;

    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;
}
