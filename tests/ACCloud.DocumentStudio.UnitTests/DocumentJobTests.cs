using System.Text.Json;
using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Contracts.Templates;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Domain.Exceptions;
using ACCloud.DocumentStudio.Infrastructure.Storage;
using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using ACCloud.DocumentStudio.TemplateEngine.Services;
using ACCloud.DocumentStudio.UnitTests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;

namespace ACCloud.DocumentStudio.UnitTests;

/// <summary>Unir documentos y trabajos asíncronos, sin base de datos.</summary>
public sealed class DocumentJobTests : IDisposable
{
    private const string BaseUrl = "https://docs.example.com";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "documentstudio-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemoryTemplateRepository _templatesRepository = new();
    private readonly InMemoryDocumentJobRepository _jobsRepository = new();
    private readonly RecordingWebhookSender _webhooks = new();
    private readonly RecordingJobSignal _signal = new();
    private readonly WorkspaceContext _workspace = TestAccounts.Context();
    private readonly TemplateService _templates;
    private readonly DocumentService _documents;
    private readonly DocumentDelivery _delivery;
    private readonly LocalFileStorage _storage;

    static DocumentJobTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public DocumentJobTests()
    {
        var compiler = new TemplateCompiler(new TemplateResolver());
        var storageOptions = Options.Create(new StorageOptions { LocalPath = _root });

        _templates = new TemplateService(_templatesRepository, compiler, TimeProvider.System, _workspace);
        _documents = new DocumentService(
            _templatesRepository,
            new DocumentGenerator(compiler, new QuestPdfRenderer(new HttpImageLoader(new HttpClient()))),
            new QuestPdfOperations());
        _storage = new LocalFileStorage(storageOptions, new TestHostEnvironment(Path.GetTempPath()), TimeProvider.System);
        _delivery = new DocumentDelivery(
            _storage,
            new HmacFileUrlSigner(Options.Create(new StorageOptions { SigningKey = new string('k', 40) }), NullLogger<HmacFileUrlSigner>.Instance),
            TimeProvider.System,
            storageOptions);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<Guid> CreateTemplateAsync(string text = "Hola {{data.nombre}}")
    {
        var created = await _templates.CreateAsync(new CreateTemplateRequest
        {
            Name = "Saludo",
            Definition = new TemplateDefinition
            {
                Sections =
                {
                    new SectionDefinition
                    {
                        Height = 10,
                        Elements = { new TextElementDefinition { Value = text, Width = 80, Height = 8 } }
                    }
                }
            },
            SampleData = JsonDocument.Parse("""{ "nombre": "Mundo" }""").RootElement
        });

        return created.Id;
    }

    private int _capacity = 100;

    /// <summary>Lo que hace el worker: reservar el siguiente trabajo y procesarlo.</summary>
    private async Task ProcessNextAsync()
    {
        var id = await _jobsRepository.ClaimNextAsync(DateTime.UtcNow, DateTime.UtcNow.AddMinutes(10), 3);
        await Processor().ProcessAsync(_jobsRepository.Jobs[id!.Value], CancellationToken.None);
    }

    private DocumentJobService JobService() => new(
        _jobsRepository, _documents, _signal, _delivery, TimeProvider.System, _workspace, Options.Create(new JobOptions { QueueCapacity = _capacity }));

    private DocumentJobProcessor Processor() => new(
        _jobsRepository, _documents, _delivery, _webhooks, TimeProvider.System, NullLogger<DocumentJobProcessor>.Instance);

    private static string[] Texts(byte[] pdf, string? password = null)
    {
        using var document = PdfDocument.Open(pdf, new ParsingOptions { Password = password ?? string.Empty });
        return document.GetPages().Select(p => p.Text).ToArray();
    }

    [Fact]
    public async Task Merge_Template_And_Uploaded_Pdf_In_Order()
    {
        var templateId = await CreateTemplateAsync();

        var merged = await _documents.MergeAsync(new MergeDocumentsRequest
        {
            FileName = "paquete",
            Items =
            {
                new MergeDocumentItem { Pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("portada")) },
                new MergeDocumentItem { TemplateId = templateId, Data = JsonDocument.Parse("""{ "nombre": "Ana" }""").RootElement },
                new MergeDocumentItem { TemplateId = templateId }
            }
        });

        var texts = Texts(merged.Content);

        Assert.Equal("paquete.pdf", merged.FileName);
        Assert.Equal(3, texts.Length);
        Assert.Contains("portada", texts[0]);
        Assert.Contains("Hola Ana", texts[1]);
        Assert.Contains("Hola Mundo", texts[2]);
    }

    [Fact]
    public async Task Render_With_Password_And_Watermark()
    {
        var templateId = await CreateTemplateAsync();

        var document = await _documents.RenderAsync(new CreateDocumentRequest
        {
            TemplateId = templateId,
            Password = "1234",
            Watermark = new WatermarkRequest { Text = "MUESTRA" }
        });

        var text = Assert.Single(Texts(document.Content, "1234"));

        Assert.Contains("Hola Mundo", text);
        Assert.Contains("MUESTRA", text);
    }

    [Fact]
    public async Task Merge_With_Unknown_Template_Is_Not_Found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _documents.MergeAsync(new MergeDocumentsRequest
        {
            Items = { new MergeDocumentItem { TemplateId = Guid.NewGuid() } }
        }));
    }

    [Fact]
    public async Task Enqueue_Validates_Before_Creating_Job()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            JobService().EnqueueAsync(new CreateDocumentRequest { TemplateId = Guid.NewGuid() }, BaseUrl));
        await Assert.ThrowsAsync<DocumentValidationException>(() =>
            JobService().EnqueueAsync(new MergeDocumentsRequest(), BaseUrl));

        Assert.Empty(_jobsRepository.Jobs);
        Assert.Equal(0, _signal.Notifications);
    }

    [Fact]
    public async Task Full_Queue_Rejects_Before_Creating_The_Job()
    {
        var templateId = await CreateTemplateAsync();
        _capacity = 1;

        await JobService().EnqueueAsync(new CreateDocumentRequest { TemplateId = templateId }, BaseUrl);

        await Assert.ThrowsAsync<QueueFullException>(() =>
            JobService().EnqueueAsync(new CreateDocumentRequest { TemplateId = templateId }, BaseUrl));

        Assert.Equal(DocumentJobStatus.Queued, Assert.Single(_jobsRepository.Jobs.Values).Status);
        Assert.Equal(1, _signal.Notifications);
    }

    [Fact]
    public async Task Payload_Is_Kept_While_Queued_And_Cleared_When_Done()
    {
        var templateId = await CreateTemplateAsync();
        var queued = await JobService().EnqueueAsync(
            new CreateDocumentRequest { TemplateId = templateId, Data = JsonDocument.Parse("""{ "nombre": "Dato sensible" }""").RootElement },
            BaseUrl);

        var job = _jobsRepository.Jobs[queued.Id];
        Assert.Contains("Dato sensible", job.Payload);

        await ProcessNextAsync();

        Assert.Equal(DocumentJobStatus.Succeeded, job.Status);
        Assert.Null(job.Payload);
        Assert.Null(job.LockedUntil);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public async Task Interrupted_Job_Is_Resumed_By_Another_Worker()
    {
        var templateId = await CreateTemplateAsync();
        var queued = await JobService().EnqueueAsync(new CreateDocumentRequest { TemplateId = templateId }, BaseUrl);
        var job = _jobsRepository.Jobs[queued.Id];

        // Un worker lo reserva y se detiene a medias (cancelación al apagar el servicio).
        await _jobsRepository.ClaimNextAsync(DateTime.UtcNow, DateTime.UtcNow.AddMinutes(10), 3);
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Processor().ProcessAsync(job, stopping.Token));

        Assert.Equal(DocumentJobStatus.Running, job.Status);
        Assert.NotNull(job.Payload); // la petición se conserva para reintentar

        // Otro worker lo retoma porque su lease ya venció.
        await ProcessNextAsync();

        Assert.Equal(DocumentJobStatus.Succeeded, job.Status);
        Assert.Equal(2, job.Attempts);
    }

    [Fact]
    public async Task Job_Succeeds_Stores_File_And_Calls_Webhook()
    {
        var templateId = await CreateTemplateAsync();
        var queued = await JobService().EnqueueAsync(
            new CreateDocumentRequest { TemplateId = templateId, WebhookUrl = "https://example.com/hook", Expiration = 15 },
            BaseUrl);

        Assert.Equal("Queued", queued.Status);
        Assert.Equal("Pending", queued.Webhook!.Status);

        await ProcessNextAsync();

        var job = await JobService().GetAsync(queued.Id, BaseUrl);

        Assert.Equal("Succeeded", job.Status);
        Assert.Equal("Delivered", job.Webhook!.Status);
        Assert.Equal(1, job.Webhook.Attempts);
        Assert.StartsWith($"{BaseUrl}/api/v1/files/", job.Result!.Url);
        Assert.Equal("Saludo.pdf", job.Result.FileName);
        Assert.InRange(job.Result.ExpiresAt, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));

        var stored = await _storage.OpenAsync(_jobsRepository.Jobs[queued.Id].FileId!.Value);
        await using (stored!.Value.Content)
        {
            Assert.Equal(job.Result.Size, stored.Value.Content.Length);
        }

        var (url, eventName, body) = Assert.Single(_webhooks.Sent);
        using var payload = JsonDocument.Parse(body);

        Assert.Equal("https://example.com/hook", url);
        Assert.Equal(DocumentJobProcessor.SucceededEvent, eventName);
        Assert.Equal(DocumentJobProcessor.SucceededEvent, payload.RootElement.GetProperty("event").GetString());
        Assert.Equal(queued.Id, payload.RootElement.GetProperty("job").GetProperty("id").GetGuid());
        Assert.Equal(job.Result.Url, payload.RootElement.GetProperty("job").GetProperty("result").GetProperty("url").GetString());
    }

    [Fact]
    public async Task Job_Failure_Is_Recorded_And_Notified()
    {
        var templateId = await CreateTemplateAsync();
        _webhooks.Result = new WebhookDeliveryResult(false, 3, "El receptor respondió 500.");

        var queued = await JobService().EnqueueAsync(
            new CreateDocumentRequest { TemplateId = templateId, Format = "png", Page = 5, WebhookUrl = "https://example.com/hook" },
            BaseUrl);

        await ProcessNextAsync();

        var job = await JobService().GetAsync(queued.Id, BaseUrl);

        Assert.Equal("Failed", job.Status);
        Assert.Contains("página 5", job.Error);
        Assert.Null(job.Result);
        Assert.Equal("Failed", job.Webhook!.Status);
        Assert.Equal(3, job.Webhook.Attempts);
        Assert.Equal(DocumentJobProcessor.FailedEvent, Assert.Single(_webhooks.Sent).Event);
    }

    [Fact]
    public async Task Job_Without_Webhook_Does_Not_Notify()
    {
        var templateId = await CreateTemplateAsync();
        await JobService().EnqueueAsync(new CreateDocumentRequest { TemplateId = templateId }, BaseUrl);

        await ProcessNextAsync();

        Assert.Empty(_webhooks.Sent);
        Assert.Equal(DocumentJobStatus.Succeeded, _jobsRepository.Jobs.Values.Single().Status);
    }

    [Fact]
    public void Job_State_Transitions_Are_Enforced()
    {
        var now = DateTime.UtcNow;
        var job = DocumentJob.Create(Guid.NewGuid(), null, DocumentJobKind.Render, null, null, "{}", now);

        Assert.Throws<DomainConflictException>(() => job.MarkSucceeded(Guid.NewGuid(), "a", "b", 1, now, now));
        Assert.Throws<DomainConflictException>(() => job.RecordWebhookDelivery(true, 1, null, now));

        job.MarkRunning(now);
        job.MarkFailed("x", now);

        Assert.Throws<DomainConflictException>(() => job.MarkFailed("y", now));
        Assert.Throws<DomainConflictException>(() => job.MarkRunning(now));
    }
}
