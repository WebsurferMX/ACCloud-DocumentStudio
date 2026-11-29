using System.Net;
using System.Text;
using ACCloud.DocumentStudio.Application.Delivery;
using ACCloud.DocumentStudio.Application.Jobs;
using ACCloud.DocumentStudio.Infrastructure.Storage;
using ACCloud.DocumentStudio.Infrastructure.Webhooks;
using ACCloud.DocumentStudio.UnitTests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.UnitTests;

public sealed class DeliveryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "documentstudio-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(Start);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private LocalFileStorage Storage() => new(
        Options.Create(new StorageOptions { LocalPath = _root }),
        new TestHostEnvironment(Path.GetTempPath()),
        _clock);

    private static HmacFileUrlSigner Signer(string key = "clave-de-pruebas-con-mas-de-32-caracteres") => new(
        Options.Create(new StorageOptions { SigningKey = key }),
        NullLogger<HmacFileUrlSigner>.Instance);

    [Fact]
    public async Task Storage_Saves_Opens_And_Deletes_Expired()
    {
        var storage = Storage();
        var content = Encoding.UTF8.GetBytes("%PDF-1.7 contenido");

        var saved = await storage.SaveAsync(content, "factura.pdf", "application/pdf", Start.UtcDateTime.AddMinutes(5));

        var opened = await storage.OpenAsync(saved.Id);
        Assert.NotNull(opened);
        await using (opened.Value.Content)
        {
            using var copy = new MemoryStream();
            await opened.Value.Content.CopyToAsync(copy);
            Assert.Equal(content, copy.ToArray());
        }

        Assert.Equal("factura.pdf", opened.Value.Info.FileName);
        Assert.Equal(content.Length, opened.Value.Info.Size);

        Assert.Equal(0, await storage.DeleteExpiredAsync(Start.UtcDateTime.AddMinutes(4)));
        Assert.Equal(1, await storage.DeleteExpiredAsync(Start.UtcDateTime.AddMinutes(6)));
        Assert.Null(await storage.OpenAsync(saved.Id));
        Assert.Empty(Directory.EnumerateFiles(_root));
    }

    [Fact]
    public async Task Storage_Unknown_Id_Is_Null()
    {
        Assert.Null(await Storage().OpenAsync(Guid.NewGuid()));
    }

    [Fact]
    public void Signed_Url_Validates_Only_Untampered()
    {
        var signer = Signer();
        var id = Guid.NewGuid();
        var expires = Start.UtcDateTime.AddHours(1);

        var url = new Uri(signer.CreateUrl("https://docs.example.com/", id, expires));
        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        var unix = long.Parse(query["expires"]!);
        var signature = query["signature"]!;

        Assert.Equal($"/api/v1/files/{id:N}", url.AbsolutePath);
        Assert.Equal(new DateTimeOffset(expires).ToUnixTimeSeconds(), unix);
        Assert.True(signer.IsValid(id, unix, signature));

        Assert.False(signer.IsValid(id, unix + 3600, signature));         // alargar la expiración
        Assert.False(signer.IsValid(Guid.NewGuid(), unix, signature));    // otro archivo
        // Firma alterada: el último carácter cambia siempre (antes se ponía "A", que fallaba si ya terminaba en "A").
        Assert.False(signer.IsValid(id, unix, signature[..^1] + (signature[^1] == 'A' ? "B" : "A")));
        Assert.False(signer.IsValid(id, unix, null));
        Assert.False(Signer("otra-clave-de-pruebas-con-mas-de-32-caracteres").IsValid(id, unix, signature));
    }

    [Fact]
    public void Short_Signing_Key_Is_Rejected()
    {
        Assert.Throws<InvalidOperationException>(() => Signer("corta"));
    }

    [Fact]
    public async Task Delivery_Rounds_Expiration_And_Hides_Expired_Url()
    {
        _clock.Now = Start.AddMilliseconds(750);
        var delivery = new DocumentDelivery(Storage(), Signer(), _clock, Options.Create(new StorageOptions()));
        var document = new Application.Documents.RenderedDocument("%PDF-"u8.ToArray(), "application/pdf", "a.pdf", null);

        var response = await delivery.StoreAsync(document, 10, "http://localhost");

        Assert.Equal(Start.UtcDateTime.AddMinutes(10), response.ExpiresAt);
        Assert.StartsWith("http://localhost/api/v1/files/", response.Url);
        Assert.Null(delivery.CreateUrl("http://localhost", Guid.NewGuid(), Start.UtcDateTime));
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.10", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("224.0.0.1", false)]
    public void Only_Public_Addresses_Are_Allowed(string address, bool expected)
    {
        Assert.Equal(expected, SafeNetworkHandler.IsPublic(IPAddress.Parse(address)));
    }

    [Fact]
    public async Task Safe_Handler_Blocks_Loopback()
    {
        using var client = new HttpClient(SafeNetworkHandler.Create(allowPrivateNetworks: false));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("http://127.0.0.1:9/"));

        Assert.Contains("no está permitido", error.Message);
    }

    [Fact]
    public async Task Image_Loader_Does_Not_Reach_Internal_Addresses()
    {
        var port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    var body = "imagen-interna"u8.ToArray();
                    await context.Response.OutputStream.WriteAsync(body);
                    context.Response.Close();
                }
                catch (Exception) when (!listener.IsListening)
                {
                    return;
                }
            }
        });

        var url = $"http://localhost:{port}/secreto.png";

        // Producción: localhost (y cualquier IP interna) bloqueado, aunque el host lo resuelva.
        var blocked = new ACCloud.DocumentStudio.Renderer.Services.HttpImageLoader(new HttpClient(SafeNetworkHandler.Create(allowPrivateNetworks: false, allowRedirects: true)));
        Assert.Null(await blocked.LoadAsync(url));

        // Desarrollo (Images:AllowPrivateNetworks=true): permitido.
        var allowed = new ACCloud.DocumentStudio.Renderer.Services.HttpImageLoader(new HttpClient(SafeNetworkHandler.Create(allowPrivateNetworks: true, allowRedirects: true)));
        Assert.Equal("imagen-interna"u8.ToArray(), await allowed.LoadAsync(url));
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task Webhook_Retries_Server_Errors_And_Signs_Body()
    {
        var handler = new StubHandler(HttpStatusCode.InternalServerError, HttpStatusCode.OK);
        var sender = Sender(handler, new WebhookOptions { SigningKey = "secreto", MaxAttempts = 3, RetryDelaysSeconds = [0] });

        var result = await sender.SendAsync("https://example.com/hook", "document.succeeded", """{"a":1}""");

        Assert.True(result.Delivered);
        Assert.Equal(2, result.Attempts);

        var request = handler.Requests[1];
        var timestamp = request.Headers.GetValues(HttpWebhookSender.TimestampHeader).Single();

        Assert.Equal("document.succeeded", request.Headers.GetValues(HttpWebhookSender.EventHeader).Single());
        Assert.Equal(
            HttpWebhookSender.Sign("secreto", timestamp, """{"a":1}"""),
            request.Headers.GetValues(HttpWebhookSender.SignatureHeader).Single());

        // Los reintentos conservan el id de entrega para que el receptor descarte duplicados.
        Assert.Equal(
            handler.Requests[0].Headers.GetValues(HttpWebhookSender.DeliveryHeader).Single(),
            request.Headers.GetValues(HttpWebhookSender.DeliveryHeader).Single());
    }

    [Fact]
    public async Task Webhook_Does_Not_Retry_Client_Errors()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, HttpStatusCode.OK);
        var sender = Sender(handler, new WebhookOptions { MaxAttempts = 3, RetryDelaysSeconds = [0] });

        var result = await sender.SendAsync("https://example.com/hook", "document.failed", "{}");

        Assert.False(result.Delivered);
        Assert.Equal(1, result.Attempts);
        Assert.Contains("404", result.LastError);
        Assert.False(handler.Requests[0].Headers.Contains(HttpWebhookSender.SignatureHeader));
    }

    [Fact]
    public async Task Webhook_Gives_Up_After_Max_Attempts()
    {
        var handler = new StubHandler(HttpStatusCode.BadGateway);
        var sender = Sender(handler, new WebhookOptions { MaxAttempts = 3, RetryDelaysSeconds = [0] });

        var result = await sender.SendAsync("https://example.com/hook", "document.failed", "{}");

        Assert.False(result.Delivered);
        Assert.Equal(3, result.Attempts);
        Assert.Equal(3, handler.Requests.Count);
    }

    private HttpWebhookSender Sender(StubHandler handler, WebhookOptions options) => new(
        new StubClientFactory(handler),
        _clock,
        Options.Create(options),
        NullLogger<HttpWebhookSender>.Instance);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _responses;
        private readonly HttpStatusCode _last;

        public StubHandler(params HttpStatusCode[] responses)
        {
            _responses = new Queue<HttpStatusCode>(responses);
            _last = responses[^1];
        }

        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var status = _responses.Count > 0 ? _responses.Dequeue() : _last;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    private sealed class StubClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
