using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Infrastructure.Import;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;

namespace ACCloud.DocumentStudio.UnitTests;

/// <summary>
/// Importación desde el enlace público de Canva, con una página sintética que imita el
/// formato observado (no se guarda ningún diseño real: traen IDs y tokens de la cuenta).
/// </summary>
public class CanvaLinkImporterTests
{
    private const string DesignUrl = "https://www.canva.com/design/DAHtest1234/AbCdEf123456/view";
    private const string MediaUrl = "https://media.canva.com/foto.png";

    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>Diseño A4 (21 × 29.7 cm): fondo, imagen recortada y girada, recuadro con contorno y dos textos.</summary>
    private static JsonObject Bootstrap() => new()
    {
        ["page"] = new JsonObject
        {
            ["Pm"] = new JsonObject
            {
                ["E"] = new JsonObject
                {
                    ["draft"] = new JsonObject
                    {
                        ["content"] = new JsonObject
                        {
                            ["C"] = new JsonObject { ["A"] = 21.0, ["B"] = 29.7, ["C"] = "A" },
                            ["D"] = "Promoción de café",
                            ["A"] = new JsonArray
                            {
                                new JsonObject
                                {
                                    ["A?"] = "i",
                                    ["D"] = new JsonObject { ["A"] = true, ["C"] = "#fdf6e3" },
                                    ["E"] = new JsonArray
                                    {
                                        // Imagen de 200×100 px en (left 50, top 300), recortada: la foto completa mide 260×100 y empieza 30 px a la izquierda.
                                        new JsonObject
                                        {
                                            ["A?"] = "I", ["A"] = 300.0, ["B"] = 50.0, ["D"] = 200.0, ["C"] = 100.0, ["E"] = 15.0,
                                            ["a"] = new JsonObject
                                            {
                                                ["B"] = new JsonObject
                                                {
                                                    ["A"] = new JsonObject { ["A?"] = "d", ["A"] = "MAfoto", ["B"] = 1 },
                                                    ["B"] = new JsonObject { ["A"] = 0.0, ["B"] = -30.0, ["D"] = 260.0, ["C"] = 100.0 }
                                                }
                                            }
                                        },
                                        // Recuadro 64×64 con contorno negro de 2 px y sin relleno, dibujado a 96×96.
                                        new JsonObject
                                        {
                                            ["A?"] = "J", ["A"] = 500.0, ["B"] = 100.0, ["D"] = 96.0, ["C"] = 96.0,
                                            ["a"] = new JsonObject { ["D"] = 64, ["C"] = 64 },
                                            ["b"] = new JsonArray
                                            {
                                                new JsonObject
                                                {
                                                    ["A"] = "M0 0H64V64H0z",
                                                    ["B"] = new JsonObject { ["A"] = false },
                                                    ["C"] = new JsonObject { ["A"] = 2, ["B"] = "#000000" }
                                                }
                                            }
                                        },
                                        // Título en mayúsculas por estilo, 40 px, centrado, en negritas.
                                        new JsonObject
                                        {
                                            ["A?"] = "K", ["A"] = 96.0, ["B"] = 48.0, ["D"] = 480.0, ["C"] = 60.0,
                                            ["a"] = new JsonObject
                                            {
                                                ["C"] = new JsonObject
                                                {
                                                    ["A"] = new JsonArray { "café de olla\n" },
                                                    ["C"] = new JsonArray
                                                    {
                                                        new JsonObject { ["0"] = "uppercase", ["C"] = "YAmontse,0", ["G"] = "40px", ["c"] = "center", ["I"] = "bold" },
                                                        new JsonObject { ["M"] = "#6b3e26" }
                                                    }
                                                }
                                            }
                                        },
                                        // Elemento que no se reconoce.
                                        new JsonObject { ["A?"] = "Z", ["A"] = 0.0, ["B"] = 0.0, ["D"] = 10.0, ["C"] = 10.0 }
                                    }
                                }
                            }
                        }
                    }
                }
            },
            ["fonts"] = new JsonArray { new JsonObject { ["A"] = "YAmontse", ["C"] = "Montserrat", ["D"] = new JsonArray() } },
            ["media"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "RASTER", ["id"] = "MAfoto",
                    ["files"] = new JsonArray
                    {
                        new JsonObject { ["url"] = "https://evil.example.com/x.png", ["width"] = 3000, ["height"] = 1000, ["mimeType"] = "image/png" },
                        new JsonObject { ["url"] = MediaUrl, ["width"] = 260, ["height"] = 100, ["mimeType"] = "image/png" }
                    }
                }
            }
        }
    };

    /// <summary>La página como la entrega Canva: el JSON dentro de JSON.parse('…') con escapes de JavaScript.</summary>
    private static string Html(JsonObject bootstrap)
    {
        var json = bootstrap.ToJsonString();
        var literal = new StringBuilder();
        foreach (var c in json)
        {
            literal.Append(c switch
            {
                '\\' => "\\\\",
                '\'' => "\\'",
                _ when c > 127 => $"\\u{(int)c:x4}",
                _ => c.ToString()
            });
        }

        return $"<!DOCTYPE html><html><head><script nonce=\"x\">window['bootstrap'] = JSON.parse('{literal}');</script></head><body></body></html>";
    }

    private sealed class FakeCanva(string html, Uri? redirectTo = null) : HttpMessageHandler
    {
        public List<Uri> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            Requested.Add(uri);

            // Como Canva: canva.link redirige a la edición del diseño, y …/edit no se entrega sin sesión.
            var response = uri.Host.EndsWith("canva.link")
                ? new HttpResponseMessage(HttpStatusCode.MovedPermanently)
                {
                    Headers = { Location = redirectTo ?? new Uri("https://www.canva.com/design/DAHtest1234/AbCdEf123456/edit?utm_source=sharebutton") }
                }
                : uri.AbsoluteUri == MediaUrl
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pixel) }
                    : uri.Host.EndsWith("canva.com") && uri.AbsolutePath.EndsWith("/edit")
                        ? new HttpResponseMessage(HttpStatusCode.Forbidden)
                        : uri.Host.EndsWith("canva.com")
                            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") }
                            : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    [Theory]
    [InlineData("https://www.canva.com/design/DAHtest1234/AbCdEf123456/edit", "https://www.canva.com/design/DAHtest1234/AbCdEf123456/view")]
    [InlineData("https://canva.com/design/DAHtest1234/AbCdEf123456/view?utm_source=x", "https://www.canva.com/design/DAHtest1234/AbCdEf123456/view")]
    [InlineData("https://www.canva.link/abc123", "https://www.canva.link/abc123")]
    public void Links_Are_Normalized_To_The_Public_View(string url, string expected)
    {
        Assert.Equal(expected, CanvaLinkImporter.NormalizeUrl(url).AbsoluteUri);
    }

    [Theory]
    [InlineData("https://www.canva.com.evil.com/design/DAH/abc/view")]
    [InlineData("http://www.canva.com/design/DAHtest1234/AbCdEf123456/view")]
    [InlineData("https://www.canva.com/design/DAHtest1234/edit")]
    [InlineData("no es un enlace")]
    public void Non_Public_Or_Foreign_Links_Are_Rejected(string url)
    {
        Assert.Throws<DocumentValidationException>(() => CanvaLinkImporter.NormalizeUrl(url));
    }

    [Fact]
    public async Task Public_Design_Becomes_Template_With_Positions_Styles_And_Images()
    {
        var canva = new FakeCanva(Html(Bootstrap()));
        var result = await new CanvaLinkImporter(new Clients(canva)).ImportAsync(DesignUrl, new CanvaLinkImportOptions());
        var definition = result.Definition;
        var elements = definition.Sections.Single().Elements;

        Assert.Equal("Promoción de café", result.Title);
        Assert.True(definition.IsImage);
        Assert.Equal(TemplateDefinition.PixelsToMm(794), definition.Page.Width);
        Assert.Equal(TemplateDefinition.PixelsToMm(1123), definition.Page.Height);

        var background = Assert.IsType<RectElementDefinition>(elements[0]);
        Assert.Equal("#FDF6E3", background.FillColor);

        // La foto completa: 30 px a la izquierda del marco y 260 px de ancho.
        var image = elements.OfType<ImageElementDefinition>().Single();
        Assert.StartsWith("data:image/png;base64,", image.Source);
        Assert.Equal((5.29f, 79.38f, 68.79f, 26.46f), (image.X, image.Y, image.Width, image.Height));

        var box = elements.OfType<RectElementDefinition>().Single(r => r.Id != "fondo");
        Assert.Equal((null as string, "#000000", 1.5f, 25.4f), (box.FillColor, box.BorderColor, box.BorderWidth, box.Width));

        var title = elements.OfType<TextElementDefinition>().Single();
        Assert.Equal("{{data.cafe_de_olla}}", title.Value);
        Assert.Equal("CAFÉ DE OLLA", (string?)result.SampleData["cafe_de_olla"]);
        Assert.Equal((30f, true, "#6B3E26", "center", "Montserrat"), (title.FontSize, title.Bold, title.Color, title.Align, title.FontFamily));
        Assert.Equal((12.7f, 25.4f), (title.X, title.Y));

        Assert.Contains(result.Warnings, w => w.Contains("rotación"));
        Assert.Contains(result.Warnings, w => w.Contains("recortadas"));
        Assert.Contains(result.Warnings, w => w.Contains("\"Z\""));
        Assert.Contains(result.Warnings, w => w.Contains("Montserrat"));

        // Nunca se pidió la imagen fuera de Canva.
        Assert.DoesNotContain(canva.Requested, u => u.Host.Contains("evil"));
    }

    [Fact]
    public async Task Short_Link_Redirecting_To_Edit_Is_Followed_As_Public_View()
    {
        var canva = new FakeCanva(Html(Bootstrap()));
        var result = await new CanvaLinkImporter(new Clients(canva)).ImportAsync("https://canva.link/zbexample123", new CanvaLinkImportOptions());

        Assert.Equal("Promoción de café", result.Title);
        Assert.Equal(
            ["https://canva.link/zbexample123", "https://www.canva.com/design/DAHtest1234/AbCdEf123456/view", MediaUrl],
            canva.Requested.Select(u => u.AbsoluteUri));
    }

    [Fact]
    public async Task Page_Without_Design_Data_Or_Redirect_Outside_Canva_Is_Rejected()
    {
        var empty = new CanvaLinkImporter(new Clients(new FakeCanva("<html><body>Inicia sesión</body></html>")));
        var error = await Assert.ThrowsAsync<DocumentValidationException>(() => empty.ImportAsync(DesignUrl, new CanvaLinkImportOptions()));
        Assert.Contains("vista pública", error.Message);

        var redirected = new CanvaLinkImporter(new Clients(new FakeCanva(Html(Bootstrap()), new Uri("https://phishing.example.com/"))));
        await Assert.ThrowsAsync<DocumentValidationException>(() => redirected.ImportAsync("https://www.canva.link/abc123", new CanvaLinkImportOptions()));

        var missingPage = new CanvaLinkImporter(new Clients(new FakeCanva(Html(Bootstrap()))));
        var pageError = await Assert.ThrowsAsync<DocumentValidationException>(() => missingPage.ImportAsync(DesignUrl, new CanvaLinkImportOptions(Page: 2)));
        Assert.Contains("tiene 1", pageError.Message);
    }

    [Fact]
    public void Javascript_String_Escapes_Are_Decoded_Without_Running_Code()
    {
        // En el JavaScript: \u00e9 → é, \' → ', \x41 → A y \\\\ → \\ (que en el JSON es una barra).
        const string html = "<script>a = JSON.parse('{\"t\":\"caf\\u00e9 \\'x\\' \\\\\\\\ \\x41\"}'); b = JSON.parse(variable);</script>";

        var json = Assert.Single(CanvaDesign.JsonParseLiterals(html));

        Assert.Equal("café 'x' \\ A", JsonDocument.Parse(json).RootElement.GetProperty("t").GetString());
    }
}
