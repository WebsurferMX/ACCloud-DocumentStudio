using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.Domain.Enums;
using ACCloud.DocumentStudio.Infrastructure.Webhooks;
using ACCloud.DocumentStudio.Persistence.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>Trabajos asíncronos contra PostgreSQL real, con la API en memoria.</summary>
[Collection(PostgresCollection.Name)]
public sealed class DocumentJobsPostgresTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string WebhookKey = "clave-webhook-pruebas";

    private readonly WebApplicationFactory<Program> _factory;

    public DocumentJobsPostgresTests(WebApplicationFactory<Program> factory)
    {
        _factory = PostgresApi.Configure(factory, builder => builder
            .UseSetting("Webhooks:SigningKey", WebhookKey)
            .UseSetting("Webhooks:AllowPrivateNetworks", "true"));
    }

    [PostgresFact]
    public async Task Async_Render_Completes_Calls_Signed_Webhook_And_Serves_File()
    {
        using var receiver = new WebhookReceiver();
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var templateId = await PostgresApi.CreateTemplateAsync(client);

        var accepted = await client.PostAsJsonAsync("/api/v1/documents/async", new
        {
            templateId,
            webhookUrl = receiver.Url,
            expiration = 30,
            watermark = new { text = "COPIA" }
        });

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.NotNull(accepted.Headers.Location);

        var queued = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        var jobId = queued.GetProperty("id").GetGuid();
        Assert.Equal("Queued", queued.GetProperty("status").GetString());

        var hook = await receiver.NextAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(DocumentJobProcessorEvents.Succeeded, hook.Event);
        Assert.Equal(HttpWebhookSender.Sign(WebhookKey, hook.Timestamp, hook.Body), hook.Signature);

        using var payload = JsonDocument.Parse(hook.Body);
        Assert.Equal(jobId, payload.RootElement.GetProperty("job").GetProperty("id").GetGuid());

        // El estado del webhook se guarda justo después de responder; se espera un momento.
        JsonElement job = default;
        for (var i = 0; i < 50; i++)
        {
            job = await client.GetFromJsonAsync<JsonElement>(accepted.Headers.Location);
            if (job.GetProperty("webhook").GetProperty("status").GetString() != "Pending")
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.Equal("Succeeded", job.GetProperty("status").GetString());
        Assert.Equal("Delivered", job.GetProperty("webhook").GetProperty("status").GetString());

        var url = job.GetProperty("result").GetProperty("url").GetString()!;
        var file = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(await file.Content.ReadAsByteArrayAsync());
        Assert.Contains("COPIA", pdf.GetPage(1).Text);
    }

    [PostgresFact]
    public async Task Unknown_Job_Is_404()
    {
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var response = await client.GetAsync($"/api/v1/jobs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task List_Returns_Only_Own_Workspace_Jobs_Newest_First()
    {
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var (_, _, other) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var templateId = await PostgresApi.CreateTemplateAsync(client);
        var otherTemplateId = await PostgresApi.CreateTemplateAsync(other);

        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var accepted = await client.PostAsJsonAsync("/api/v1/documents/async", new { templateId });
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            ids.Add((await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        }

        var otherAccepted = await other.PostAsJsonAsync("/api/v1/documents/async", new { templateId = otherTemplateId });
        Assert.Equal(HttpStatusCode.Accepted, otherAccepted.StatusCode);

        var list = await client.GetFromJsonAsync<JsonElement[]>("/api/v1/jobs?limit=10");

        Assert.NotNull(list);
        Assert.Equal([ids[1], ids[0]], list.Select(j => j.GetProperty("id").GetGuid()).ToArray());

        var limited = await client.GetFromJsonAsync<JsonElement[]>("/api/v1/jobs?limit=1");
        Assert.Equal(ids[1], Assert.Single(limited!).GetProperty("id").GetGuid());
    }

    private static class DocumentJobProcessorEvents
    {
        public const string Succeeded = Application.Jobs.DocumentJobProcessor.SucceededEvent;
    }

    /// <summary>Servidor HTTP mínimo en localhost que guarda cada POST recibido.</summary>
    private sealed class WebhookReceiver : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Channel<(string Event, string Timestamp, string Signature, string Body)> _received =
            Channel.CreateUnbounded<(string, string, string, string)>();

        public WebhookReceiver()
        {
            var port = FreePort();
            Url = $"http://localhost:{port}/hook/";
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        public string Url { get; }

        public async Task<(string Event, string Timestamp, string Signature, string Body)> NextAsync(TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            return await _received.Reader.ReadAsync(cts.Token);
        }

        public void Dispose() => _listener.Close();

        private async Task LoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;

                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception) when (!_listener.IsListening)
                {
                    return;
                }

                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync();

                await _received.Writer.WriteAsync((
                    context.Request.Headers[HttpWebhookSender.EventHeader] ?? string.Empty,
                    context.Request.Headers[HttpWebhookSender.TimestampHeader] ?? string.Empty,
                    context.Request.Headers[HttpWebhookSender.SignatureHeader] ?? string.Empty,
                    body));

                context.Response.StatusCode = 204;
                context.Response.Close();
            }
        }

        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
