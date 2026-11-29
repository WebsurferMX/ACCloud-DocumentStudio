using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ACCloud.DocumentStudio.UnitTests.Postgres;

/// <summary>Plantillas de imagen e importación de PowerPoint a través de la API, con PostgreSQL real.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ImageTemplatesPostgresTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ImageTemplatesPostgresTests(WebApplicationFactory<Program> factory)
    {
        _factory = PostgresApi.Configure(factory);
    }

    [PostgresFact]
    public async Task Catalog_Lists_Gallery_With_Category_Kind_And_Pixel_Size()
    {
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);

        var catalog = await client.GetFromJsonAsync<JsonElement[]>("/api/templates/builtin/catalog");
        var post = catalog!.Single(t => t.GetProperty("name").GetString() == "img-post-promocion");
        var invoice = catalog!.Single(t => t.GetProperty("name").GetString() == "cfdi-factura");

        Assert.Equal(("Imagen", "image", 1080, 1080),
            (post.GetProperty("category").GetString(), post.GetProperty("kind").GetString(),
             post.GetProperty("widthPx").GetInt32(), post.GetProperty("heightPx").GetInt32()));
        Assert.Equal(("CFDI", "document", JsonValueKind.Null),
            (invoice.GetProperty("category").GetString(), invoice.GetProperty("kind").GetString(), invoice.GetProperty("widthPx").ValueKind));

        var sample = await client.GetFromJsonAsync<JsonElement>("/api/templates/builtin/img-post-promocion/sample-data");
        Assert.Equal("30%", sample.GetProperty("descuento").GetString());
    }

    [PostgresFact]
    public async Task Image_Template_Generates_Png_By_Default_And_Pdf_On_Request()
    {
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);
        var created = await client.PostAsJsonAsync("/api/v1/templates/from-builtin", new { builtIn = "img-banner-evento", name = "Banner" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var templateId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var png = await client.PostAsJsonAsync("/api/v1/documents", new { templateId });
        Assert.Equal(HttpStatusCode.OK, png.StatusCode);
        Assert.Equal("image/png", png.Content.Headers.ContentType?.MediaType);
        var bytes = await png.Content.ReadAsByteArrayAsync();
        Assert.Equal(1600, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(900, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));

        var pdf = await client.PostAsJsonAsync("/api/v1/documents", new { templateId, format = "pdf" });
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);

        // Las plantillas de documento siguen saliendo en PDF sin indicar formato.
        var documentTemplate = await PostgresApi.CreateTemplateAsync(client);
        var document = await client.PostAsJsonAsync("/api/v1/documents", new { templateId = documentTemplate });
        Assert.Equal("application/pdf", document.Content.Headers.ContentType?.MediaType);
    }

    [PostgresFact]
    public async Task Pptx_Upload_Creates_Image_Template_With_Bound_Texts()
    {
        var (_, _, client) = await PostgresApi.CreateWorkspaceAsync(_factory);

        using var pptx = ImageTemplatesTests.BuildPptx();
        using var form = new MultipartFormDataContent();
        var file = new StreamContent(pptx);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.presentationml.presentation");
        form.Add(file, "file", "promo-canva.pptx");
        form.Add(new StringContent("Promoción de invierno"), "name");

        var response = await client.PostAsync("/api/v1/templates/import/pptx", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var template = body.GetProperty("template");
        Assert.Equal("Promoción de invierno", template.GetProperty("name").GetString());
        Assert.Equal("image", template.GetProperty("definition").GetProperty("kind").GetString());
        Assert.Equal("¡Gran venta\nde invierno!", template.GetProperty("sampleData").GetProperty("gran_venta_de").GetString());
        Assert.Contains(body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("Canva Sans"));

        // Se puede generar de inmediato con sus datos de prueba (la fuente de Canva cae a la predeterminada).
        var png = await client.PostAsJsonAsync("/api/v1/documents", new { templateId = template.GetProperty("id").GetGuid() });
        Assert.Equal("image/png", png.Content.Headers.ContentType?.MediaType);

        using var bad = new MultipartFormDataContent { { new ByteArrayContent("no es pptx"u8.ToArray()), "file", "x.pptx" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/templates/import/pptx", bad)).StatusCode);
    }
}
