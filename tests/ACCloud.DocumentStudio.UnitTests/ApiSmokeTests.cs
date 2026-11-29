using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.UnitTests.Fakes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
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
        // Sin base: una key fija.
        _factory = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .UseSetting("Storage:Provider", "local")
            .UseSetting("Storage:LocalPath", Path.Combine(Path.GetTempPath(), "documentstudio-tests", "api-smoke"))
            .ConfigureTestServices(services => services.AddScoped<IApiKeyAuthenticator, FixedKeyAuthenticator>()));
    }

    /// <summary>Cliente con la API key fija.</summary>
    private HttpClient Client()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", FixedKeyAuthenticator.Key);
        return client;
    }

    [Fact]
    public async Task Swagger_Document_Is_Generated()
    {
        var response = await Client().GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/templates", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cfdi_Render_Accepts_Raw_Xml()
    {
        var xml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "factura-ejemplo.xml"));

        var response = await Client().PostAsync(
            "/api/cfdi/render",
            new StringContent(xml, Encoding.UTF8, "application/xml"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Stored_Templates_Return_503_Without_Database()
    {
        // En "Testing" no se cargan user-secrets, así que no hay cadena de conexión.
        var response = await Client().GetAsync("/api/v1/templates");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("ConnectionStrings:DocumentStudio", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Merge_Uploaded_Pdfs_As_Url_And_Download()
    {
        var client = Client();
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

        var response = await Client().PostAsync(
            "/api/v1/documents/merge", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("webhookUrl", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Async_Returns_503_Without_Database()
    {
        var pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("uno"));
        var body = $$"""{ "items": [ { "pdf": "{{pdf}}" } ] }""";

        var response = await Client().PostAsync(
            "/api/v1/documents/merge/async", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Expired_Link_Returns_410()
    {
        var client = Client();
        var signer = _factory.Services.GetRequiredService<ACCloud.DocumentStudio.Application.Delivery.IFileUrlSigner>();
        var url = signer.CreateUrl("http://localhost", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1));

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_File_Signature_Returns_403()
    {
        var response = await Client().GetAsync(
            $"/api/v1/files/{Guid.NewGuid():N}?expires=4102444800&signature=abc");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_Template_Returns_400_Problem()
    {
        var response = await Client().PostAsync(
            "/api/render",
            new StringContent("""{ "template": { "elements": [ { "value": "sin tipo" } ] } }""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Missing_Or_Invalid_Key_Returns_401()
    {
        var anonymous = await _factory.CreateClient().GetAsync("/api/templates/builtin");

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("application/problem+json", anonymous.Content.Headers.ContentType?.MediaType);
        Assert.Contains("X-API-Key", await anonymous.Content.ReadAsStringAsync());
        Assert.NotEmpty(anonymous.Headers.WwwAuthenticate);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", "dsk_inventada");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/templates/builtin")).StatusCode);

        var bearer = _factory.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", FixedKeyAuthenticator.Key);
        Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync("/api/templates/builtin")).StatusCode);
    }

    [Fact]
    public async Task Signed_Download_Does_Not_Need_Api_Key()
    {
        var pdf = Convert.ToBase64String(PdfOperationsTests.Pdf("uno"));
        var body = $$"""{ "output": "url", "items": [ { "pdf": "{{pdf}}" } ] }""";
        var created = await Client().PostAsync("/api/v1/documents/merge", new StringContent(body, Encoding.UTF8, "application/json"));
        using var json = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync());

        var download = await _factory.CreateClient().GetAsync(json.RootElement.GetProperty("url").GetString());

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
    }

    [Fact]
    public async Task Authenticated_Requests_Have_No_Rate_Limit()
    {
        // Uso ilimitado: con API key no hay cuota ni límite por minuto.
        var client = Client();

        for (var i = 0; i < 200; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/templates/builtin")).StatusCode);
        }
    }

    [Fact]
    public async Task Requests_Without_Valid_Key_Are_Limited_Per_Ip()
    {
        var factory = _factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:AnonymousPerMinute", "3"));
        var anonymous = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/templates/builtin")).StatusCode);
        }

        var limited = await anonymous.GetAsync("/api/templates/builtin");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [Fact]
    public async Task Admin_Is_Disabled_Without_Admin_Key()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", new string('x', 40));

        var response = await client.GetAsync("/api/admin/workspaces");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Admin:ApiKey", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Workspace_Key_Cannot_Use_Admin_Routes()
    {
        var response = await Client().GetAsync("/api/admin/workspaces");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Preview_Renders_Unsaved_Definition()
    {
        var body = """
            { "definition": { "sections": [ { "height": 20, "elements": [ { "type": "text", "value": "Hola {{data.nombre}}", "width": 80, "height": 10 } ] } ] },
              "data": { "nombre": "Editor" }, "page": 1, "dpi": 72 }
            """;

        var response = await Client().PostAsync("/api/v1/preview", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("1", response.Headers.GetValues("X-Total-Pages").Single());

        var pdf = await Client().PostAsync(
            "/api/v1/preview",
            new StringContent(body.Replace("\"page\": 1", "\"format\": \"pdf\", \"page\": 1"), Encoding.UTF8, "application/json"));
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Preview_Reports_Expression_Errors_As_400()
    {
        var body = """{ "definition": { "sections": [ { "height": 10, "elements": [ { "type": "text", "value": "{{ ifNull(data.x }}", "width": 50, "height": 5 } ] } ] } }""";

        var response = await Client().PostAsync("/api/v1/preview", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Editor_Pages_Need_No_Key_And_Send_Security_Headers()
    {
        var anonymous = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // 200 si el editor está compilado (wwwroot/editor); si no, 404 con instrucciones.
        // Nunca 401 ni redirección (antes /editor/ se redirigía a sí mismo).
        foreach (var path in new[] { "/editor", "/editor/" })
        {
            Assert.Contains((await anonymous.GetAsync(path)).StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NotFound });
        }

        var page = await anonymous.GetAsync("/editor/templates/" + Guid.NewGuid());
        Assert.Contains(page.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NotFound });

        var csp = page.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("frame-ancestors 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
    }

    [Fact]
    public async Task Workspace_Session_Can_Be_Created_With_Api_Key()
    {
        var response = await Client().PostAsync(
            "/api/v1/editor-sessions", new StringContent("""{ "expiresInMinutes": 30 }""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("token").GetString()!;

        Assert.StartsWith("dse_", token);
        Assert.Equal("workspace", json.RootElement.GetProperty("scope").GetString());
        Assert.EndsWith("/editor/#token=" + token, json.RootElement.GetProperty("editorUrl").GetString());

        var tooLong = await Client().PostAsync(
            "/api/v1/editor-sessions", new StringContent("""{ "expiresInMinutes": 100000 }""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Theory]
    [InlineData("pago-ejemplo.xml", "RECIBO ELECTRÓNICO DE PAGO")]
    [InlineData("nomina-ejemplo.xml", "RECIBO DE NÓMINA")]
    [InlineData("nota-credito-ejemplo.xml", "NOTA DE CRÉDITO")]
    public async Task Cfdi_Render_Picks_Template_By_Voucher_Type_And_Attaches_Xml(string sample, string title)
    {
        var xml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", sample));

        var response = await Client().PostAsync("/api/cfdi/render?attachXml=true", new StringContent(xml, Encoding.UTF8, "application/xml"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains(title, pdf.GetPage(1).Text);

        Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
        var file = Assert.Single(files);
        Assert.EndsWith(".xml", file.Name);
        Assert.Equal(xml, Encoding.UTF8.GetString(file.Bytes.ToArray()));
    }

    [Fact]
    public async Task Cfdi_Render_Without_Attach_Has_No_Embedded_Files()
    {
        var xml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "factura-ejemplo.xml"));
        var body = System.Text.Json.JsonSerializer.Serialize(new { xml, attachXml = false });

        var response = await Client().PostAsync("/api/cfdi/render", new StringContent(body, Encoding.UTF8, "application/json"));

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        Assert.False(pdf.Advanced.TryGetEmbeddedFiles(out var files) && files.Count > 0);
    }
}
