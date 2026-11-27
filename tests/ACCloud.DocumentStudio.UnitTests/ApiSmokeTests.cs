using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ACCloud.DocumentStudio.UnitTests;

/// <summary>Levanta la API en memoria (sin base de datos).</summary>
public sealed class ApiSmokeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ApiSmokeTests(WebApplicationFactory<Program> factory)
    {
        // Entorno "Testing": no aplica migraciones al arrancar.
        // Los archivos generados van a una carpeta temporal, no al árbol del código.
        _factory = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .UseSetting("Storage:LocalPath", Path.Combine(Path.GetTempPath(), "documentstudio-tests", "api-smoke")));
    }

    [Fact]
    public async Task Swagger_Document_Is_Generated()
    {
        var response = await _factory.CreateClient().GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/templates", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cfdi_Render_Accepts_Raw_Xml()
    {
        var xml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "factura-ejemplo.xml"));

        var response = await _factory.CreateClient().PostAsync(
            "/api/cfdi/render",
            new StringContent(xml, Encoding.UTF8, "application/xml"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Stored_Templates_Return_503_Without_Database()
    {
        // En "Testing" no se cargan user-secrets, así que no hay cadena de conexión.
        var response = await _factory.CreateClient().GetAsync("/api/v1/templates");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("ConnectionStrings:DocumentStudio", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Merge_Uploaded_Pdfs_As_Url_And_Download()
    {
        var client = _factory.CreateClient();
        var pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("uno"));
        var body = $$"""
            { "output": "url", "expiration": 5, "fileName": "unidos", "password": "abc",
              "items": [ { "pdf": "{{pdf}}" }, { "pdf": "{{pdf}}" } ] }
            """;

        var response = await client.PostAsync("/api/v1/documents/merge", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var url = json.RootElement.GetProperty("url").GetString()!;

        Assert.Equal("unidos.pdf", json.RootElement.GetProperty("fileName").GetString());

        var download = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", download.Content.Headers.ContentDisposition?.DispositionType);

        using var merged = UglyToad.PdfPig.PdfDocument.Open(
            await download.Content.ReadAsByteArrayAsync(),
            new UglyToad.PdfPig.ParsingOptions { Password = "abc" });
        Assert.Equal(2, merged.NumberOfPages);

        var asAttachment = await client.GetAsync(url + "&download=true");
        Assert.Equal("attachment", asAttachment.Content.Headers.ContentDisposition?.DispositionType);

        var tampered = await client.GetAsync(url.Replace("expires=", "expires=1"));
        Assert.Equal(HttpStatusCode.Forbidden, tampered.StatusCode);
    }

    [Fact]
    public async Task Webhook_On_Sync_Route_Returns_400()
    {
        var pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("uno"));
        var body = $$"""{ "webhookUrl": "https://example.com", "items": [ { "pdf": "{{pdf}}" } ] }""";

        var response = await _factory.CreateClient().PostAsync(
            "/api/v1/documents/merge", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("webhookUrl", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Async_Returns_503_Without_Database()
    {
        var pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("uno"));
        var body = $$"""{ "items": [ { "pdf": "{{pdf}}" } ] }""";

        var response = await _factory.CreateClient().PostAsync(
            "/api/v1/documents/merge/async", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Expired_Link_Returns_410()
    {
        var client = _factory.CreateClient();
        var signer = _factory.Services.GetRequiredService<ACCloud.DocumentStudio.Application.Delivery.IFileUrlSigner>();
        var url = signer.CreateUrl("http://localhost", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1));

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_File_Signature_Returns_403()
    {
        var response = await _factory.CreateClient().GetAsync(
            $"/api/v1/files/{Guid.NewGuid():N}?expires=4102444800&signature=abc");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_Template_Returns_400_Problem()
    {
        var response = await _factory.CreateClient().PostAsync(
            "/api/render",
            new StringContent("""{ "template": { "elements": [ { "value": "sin tipo" } ] } }""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
