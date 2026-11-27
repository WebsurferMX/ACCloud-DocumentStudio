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

    public void Add(DocumentJob job) => Jobs[job.Id] = job;

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<int> FailUnfinishedAsync(DateTime createdBefore, string error, DateTime now, CancellationToken cancellationToken = default)
    {
        var pending = Jobs.Values.Where(j => j.CreatedAt < createdBefore && !j.IsFinished).ToList();
        pending.ForEach(j => j.MarkFailed(error, now));
        return Task.FromResult(pending.Count);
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

internal sealed class RecordingJobQueue : IDocumentJobQueue
{
    public List<DocumentJobWorkItem> Items { get; } = new();

    public bool Accept { get; set; } = true;

    public bool TryEnqueue(DocumentJobWorkItem item)
    {
        if (Accept)
        {
            Items.Add(item);
        }

        return Accept;
    }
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
