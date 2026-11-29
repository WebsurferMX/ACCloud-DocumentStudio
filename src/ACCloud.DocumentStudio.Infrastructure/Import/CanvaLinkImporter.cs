using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;

namespace ACCloud.DocumentStudio.Infrastructure.Import;

/// <summary>
/// Importa un diseño desde su enlace de vista pública de Canva.
///
/// No es una API oficial. La página pública incluye, para dibujar el diseño en el
/// navegador, un <c>JSON.parse('…')</c> asignado a <c>window['bootstrap']</c> con:
/// <list type="bullet">
/// <item><c>…draft.content</c>: el documento en el formato compacto de Canva (claves de una letra).</item>
/// <item>La lista de imágenes (<c>type: RASTER</c>) con las URLs de sus archivos.</item>
/// <item>Las fuentes (<c>{A: "YA…", C: "Montserrat", D: [...]}</c>).</item>
/// </list>
/// Formato observado (contenido versión 4, esquema "B", noviembre de 2026):
/// página <c>{A?: "i", C: {A: ancho, B: alto, C: unidad}, D: fondo, E: elementos}</c>;
/// elementos con <c>A</c> = arriba, <c>B</c> = izquierda, <c>D</c> = ancho, <c>C</c> = alto
/// (en px a 96 dpi), <c>E</c> = rotación en grados y <c>F</c> = transparencia; tipos
/// <c>I</c> imagen, <c>K</c> texto y <c>J</c> forma vectorial.
///
/// Nunca se ejecuta código de la página: la cadena del JSON se decodifica a mano. Solo
/// se descargan URLs https de dominios de Canva, con el cliente protegido contra SSRF.
/// </summary>
public sealed partial class CanvaLinkImporter : ICanvaLinkImporter
{
    public const string HttpClientName = "canva";

    /// <summary>Tamaño máximo de la página de Canva y de cada imagen.</summary>
    private const int MaxPageBytes = 8 * 1024 * 1024;


    private readonly IHttpClientFactory _clients;

    public CanvaLinkImporter(IHttpClientFactory clients)
    {
        _clients = clients;
    }

    public async Task<TemplateImportResult> ImportAsync(
        string url,
        CanvaLinkImportOptions options,
        CancellationToken cancellationToken = default)
    {
        var uri = NormalizeUrl(url);
        var client = _clients.CreateClient(HttpClientName);

        string html;
        try
        {
            using var response = await GetFollowingCanvaRedirectsAsync(client, uri, cancellationToken);

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                throw new DocumentValidationException(
                    "Canva no muestra ese diseño sin iniciar sesión. Crea un enlace de vista pública: Compartir → Más → Enlace de vista pública.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new DocumentValidationException($"Canva respondió {(int)response.StatusCode} al abrir el enlace. Intenta de nuevo más tarde.");
            }

            html = await ReadLimitedAsync(response.Content, MaxPageBytes, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new DocumentValidationException("No se pudo abrir el enlace de Canva.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DocumentValidationException("Canva tardó demasiado en responder.", ex);
        }

        var design = CanvaDesign.Parse(html);
        var images = new Dictionary<string, string?>();

        // Primero se descargan las imágenes que usa la página elegida.
        foreach (var mediaId in CanvaConverter.MediaIds(design, options.Page))
        {
            images[mediaId] = await DownloadImageAsync(client, design, mediaId, cancellationToken);
        }

        return CanvaConverter.Convert(design, options, images);
    }

    // ---------------- Enlaces ----------------

    /// <summary>
    /// Sigue las redirecciones a mano (el cliente no las sigue solo): cada salto debe ser
    /// https y de Canva, y un enlace de diseño se cambia a su vista pública. canva.link
    /// redirige a …/edit, que Canva no entrega sin sesión; …/view sí.
    /// </summary>
    private static async Task<HttpResponseMessage> GetFollowingCanvaRedirectsAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        for (var hop = 0; ; hop++)
        {
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;

            if (status is < 300 or >= 400 || response.Headers.Location is not { } location)
            {
                return response;
            }

            response.Dispose();

            if (hop >= 5)
            {
                throw new DocumentValidationException("El enlace de Canva redirige demasiadas veces.");
            }

            var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
            if (next.Scheme != Uri.UriSchemeHttps || !IsCanvaHost(next.Host))
            {
                throw new DocumentValidationException("El enlace no lleva a un diseño de Canva.");
            }

            uri = DesignPath().IsMatch(next.AbsolutePath) ? NormalizeUrl(next.AbsoluteUri) : next;
        }
    }

    /// <summary>
    /// Acepta canva.link/… (se sigue la redirección) y canva.com/design/{id}/{token}/…;
    /// en este último se pide siempre la vista pública (/view).
    /// </summary>
    internal static Uri NormalizeUrl(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !IsCanvaHost(uri.Host))
        {
            throw new DocumentValidationException(
                "Pega un enlace de Canva, por ejemplo https://www.canva.link/… o https://www.canva.com/design/…/view.");
        }

        var design = DesignPath().Match(uri.AbsolutePath);
        if (design.Success)
        {
            return new Uri($"https://www.canva.com/design/{design.Groups["id"].Value}/{design.Groups["token"].Value}/view");
        }

        if (uri.Host.EndsWith("canva.com", StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath.StartsWith("/design/", StringComparison.Ordinal))
        {
            throw new DocumentValidationException(
                "Ese enlace no es público: le falta el código de acceso. En Canva usa Compartir → Más → Enlace de vista pública.");
        }

        return uri;
    }

    internal static bool IsCanvaHost(string host) =>
        host.Equals("canva.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".canva.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("canva.link", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".canva.link", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^/design/(?<id>[A-Za-z0-9_-]{6,})/(?<token>[A-Za-z0-9_-]{6,})(/[a-z]*)?/?$")]
    private static partial Regex DesignPath();

    private static async Task<string> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        var bytes = await ReadBytesLimitedAsync(content, maxBytes, cancellationToken)
                    ?? throw new DocumentValidationException("La página de Canva es demasiado grande.");
        return Encoding.UTF8.GetString(bytes);
    }

    private static async Task<byte[]?> ReadBytesLimitedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maxBytes)
        {
            return null;
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + read > maxBytes)
            {
                return null;
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    private static async Task<string?> DownloadImageAsync(HttpClient client, CanvaDesign design, string mediaId, CancellationToken cancellationToken)
    {
        if (!design.Media.TryGetValue(mediaId, out var media))
        {
            return null;
        }

        foreach (var file in media.Files)
        {
            if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var fileUri) || fileUri.Scheme != Uri.UriSchemeHttps || !IsCanvaHost(fileUri.Host))
            {
                continue;
            }

            try
            {
                using var response = await GetFollowingCanvaRedirectsAsync(client, fileUri, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var bytes = await ReadBytesLimitedAsync(response.Content, PptxTemplateImporter.MaxImageBytes, cancellationToken);
                if (bytes is null)
                {
                    continue;
                }

                var mime = file.MimeType is "image/png" or "image/jpeg" or "image/gif"
                    ? file.MimeType
                    : response.Content.Headers.ContentType?.MediaType;
                if (mime is not ("image/png" or "image/jpeg" or "image/gif"))
                {
                    continue;
                }

                return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            }
            catch (Exception ex) when (ex is HttpRequestException or DocumentValidationException)
            {
                // Falló o redirigió fuera de Canva: se intenta con el siguiente tamaño.
            }
        }

        return null;
    }
}

/// <summary>Datos de un diseño leídos de la página pública de Canva.</summary>
internal sealed record CanvaDesign(
    JsonObject Content,
    IReadOnlyDictionary<string, CanvaMedia> Media,
    IReadOnlyDictionary<string, string> Fonts)
{
    public string? Title => Content["D"]?.GetValueKind() == JsonValueKind.String ? (string?)Content["D"] : null;

    public JsonArray Pages => Content["A"] as JsonArray ?? [];

    public static CanvaDesign Parse(string html)
    {
        foreach (var json in JsonParseLiterals(html))
        {
            JsonNode? root;
            try
            {
                root = JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                continue;
            }

            if (FindContent(root) is not { } content)
            {
                continue;
            }

            var media = new Dictionary<string, CanvaMedia>(StringComparer.Ordinal);
            var fonts = new Dictionary<string, string>(StringComparer.Ordinal);
            Collect(root, media, fonts);

            return new CanvaDesign(content, media, fonts);
        }

        throw new DocumentValidationException(
            "No se encontró el diseño en la página de Canva. Verifica que sea un enlace de vista pública " +
            "(Compartir → Más → Enlace de vista pública). Si lo es, Canva pudo haber cambiado su página.");
    }

    /// <summary>
    /// Cada <c>JSON.parse('…')</c> de la página, con la cadena de JavaScript decodificada
    /// (escapes \uXXXX, \xXX, \n, \', \\…). No se ejecuta nada.
    /// </summary>
    internal static IEnumerable<string> JsonParseLiterals(string html)
    {
        const string marker = "JSON.parse(";
        for (var start = html.IndexOf(marker, StringComparison.Ordinal); start >= 0; start = html.IndexOf(marker, start + 1, StringComparison.Ordinal))
        {
            var i = start + marker.Length;
            if (i >= html.Length || html[i] is not ('\'' or '"'))
            {
                continue;
            }

            var quote = html[i++];
            var text = new StringBuilder();
            var closed = false;

            for (; i < html.Length; i++)
            {
                var c = html[i];
                if (c == quote)
                {
                    closed = true;
                    break;
                }

                if (c != '\\' || i + 1 >= html.Length)
                {
                    text.Append(c);
                    continue;
                }

                var next = html[++i];
                switch (next)
                {
                    case 'u' when i + 4 < html.Length && int.TryParse(html.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code):
                        text.Append((char)code);
                        i += 4;
                        break;
                    case 'x' when i + 2 < html.Length && int.TryParse(html.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex):
                        text.Append((char)hex);
                        i += 2;
                        break;
                    case 'n': text.Append('\n'); break;
                    case 't': text.Append('\t'); break;
                    case 'r': text.Append('\r'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    default: text.Append(next); break;
                }
            }

            if (closed && text.Length > 0 && text[0] is '{' or '[')
            {
                yield return text.ToString();
            }
        }
    }

    private static JsonObject? FindContent(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["draft"] is JsonObject draft && draft["content"] is JsonObject content && content["A"] is JsonArray)
                {
                    return content;
                }

                foreach (var (_, child) in obj)
                {
                    if (FindContent(child) is { } found)
                    {
                        return found;
                    }
                }

                return null;
            case JsonArray array:
                foreach (var child in array)
                {
                    if (FindContent(child) is { } found)
                    {
                        return found;
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static void Collect(JsonNode? node, Dictionary<string, CanvaMedia> media, Dictionary<string, string> fonts)
    {
        switch (node)
        {
            case JsonObject obj:
                // Imagen: {type: "RASTER", id, files: [{url, width, height, mimeType}]}.
                if (Text(obj, "type") is "RASTER" or "VECTOR" && Text(obj, "id") is { } id && obj["files"] is JsonArray files)
                {
                    var list = files.OfType<JsonObject>()
                        .Select(f => new CanvaFile(Text(f, "url") ?? string.Empty, Number(f, "width"), Number(f, "height"), Text(f, "mimeType")))
                        .Where(f => f.Url.Length > 0)
                        // Primero el más grande hasta 2400 px; después los demás, de mayor a menor.
                        .OrderBy(f => f.Width > 2400 ? 1 : 0)
                        .ThenByDescending(f => f.Width)
                        .ToList();
                    media.TryAdd(id, new CanvaMedia(id, Text(obj, "type")!, list));
                }

                // Fuente: {A: "YA…", C: "Montserrat", D: [estilos]}.
                if (Text(obj, "A") is { } fontId && fontId.StartsWith("YA", StringComparison.Ordinal)
                    && Text(obj, "C") is { Length: > 0 } family && obj["D"] is JsonArray)
                {
                    fonts.TryAdd(fontId, family);
                }

                foreach (var (_, child) in obj)
                {
                    Collect(child, media, fonts);
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    Collect(child, media, fonts);
                }

                break;
        }
    }

    internal static string? Text(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static double Number(JsonObject? obj, string key, double fallback = 0) =>
        obj?[key] is JsonValue value && value.TryGetValue<double>(out var number) ? number : fallback;
}

internal sealed record CanvaMedia(string Id, string Type, IReadOnlyList<CanvaFile> Files);

internal sealed record CanvaFile(string Url, double Width, double Height, string? MimeType);

/// <summary>Convierte una página del formato de Canva en una plantilla.</summary>
internal static partial class CanvaConverter
{
    private const double PxToMm = 25.4 / 96;

    /// <summary>Imágenes que usa la página (fondo e imágenes), para descargarlas antes de convertir.</summary>
    public static IEnumerable<string> MediaIds(CanvaDesign design, int pageNumber)
    {
        if (PageAt(design, pageNumber) is not { } page)
        {
            yield break;
        }

        if (MediaRef(page["D"]?["B"]?["A"]) is { } background)
        {
            yield return background;
        }

        foreach (var element in (page["E"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (CanvaDesign.Text(element, "A?") == "I" && MediaRef(element["a"]?["B"]?["A"]) is { } id)
            {
                yield return id;
            }
        }
    }

    public static TemplateImportResult Convert(CanvaDesign design, CanvaLinkImportOptions options, IReadOnlyDictionary<string, string?> images)
    {
        var pages = design.Pages;
        if (pages.Count == 0)
        {
            throw new DocumentValidationException("El diseño de Canva no tiene páginas.");
        }

        if (options.Page < 1 || options.Page > pages.Count)
        {
            throw new DocumentValidationException($"La página {options.Page} no existe; el diseño tiene {pages.Count}.");
        }

        var page = PageAt(design, options.Page)!;
        var context = new Context(design, images, options.BindTexts);
        var (widthPx, heightPx) = PageSizePx(page["C"] as JsonObject ?? design.Content["C"] as JsonObject, context);
        var image = !string.Equals(options.Kind, TemplateDefinition.DocumentKind, StringComparison.OrdinalIgnoreCase);

        var width = image ? TemplateDefinition.PixelsToMm((int)Math.Round(widthPx)) : Mm(widthPx);
        var height = image ? TemplateDefinition.PixelsToMm((int)Math.Round(heightPx)) : Mm(heightPx);

        ImportBackground(page["D"] as JsonObject, width, height, context);

        foreach (var element in (page["E"] as JsonArray ?? []).OfType<JsonObject>())
        {
            ImportElement(element, context);
        }

        if (context.Fonts.Count > 0)
        {
            context.Warn(
                $"El diseño usa las fuentes {string.Join(", ", context.Fonts.Order())}. " +
                "Las que no estén instaladas en el servidor se dibujan con la fuente predeterminada.");
        }

        if (pages.Count > 1)
        {
            context.Warn($"El diseño tiene {pages.Count} páginas; se importó la {options.Page}.");
        }

        var definition = new TemplateDefinition
        {
            Kind = image ? TemplateDefinition.ImageKind : TemplateDefinition.DocumentKind,
            Page = new PageDefinition
            {
                Width = width,
                Height = height,
                Margin = new MarginDefinition { Top = 0, Right = 0, Bottom = 0, Left = 0 }
            },
            Sections = [new SectionDefinition { Name = "diseño", Height = height, Elements = context.Elements }]
        };

        return new TemplateImportResult(definition, context.Sample, context.Warnings, pages.Count, design.Title);
    }

    private static JsonObject? PageAt(CanvaDesign design, int number) =>
        number >= 1 && number <= design.Pages.Count ? design.Pages[number - 1] as JsonObject : null;

    /// <summary>
    /// Tamaño de la página en px. Unidad observada: "A" = centímetros (A4 = 21 × 29.7).
    /// Sin unidad o con otra, se toma en píxeles si el tamaño es razonable.
    /// </summary>
    private static (double Width, double Height) PageSizePx(JsonObject? size, Context context)
    {
        var w = CanvaDesign.Number(size, "A", 1080);
        var h = CanvaDesign.Number(size, "B", 1080);
        var unit = size is null ? null : CanvaDesign.Text(size, "C");

        if (unit == "A")
        {
            return (w * 96 / 2.54, h * 96 / 2.54);
        }

        if (Math.Max(w, h) < 100)
        {
            context.Warn("No se reconoció la unidad del tamaño de página; revisa el tamaño en el editor.");
        }

        return (w, h);
    }

    private static void ImportBackground(JsonObject? background, float width, float height, Context context)
    {
        if (background is null)
        {
            return;
        }

        if (CanvaDesign.Text(background, "C") is { } color && ParseColor(color) is { } fill)
        {
            context.Add(new RectElementDefinition { Id = "fondo", X = 0, Y = 0, Width = width, Height = height, FillColor = fill, BorderColor = null, BorderWidth = 0 });
        }

        if (background["B"] is JsonObject picture && MediaRef(picture["A"]) is { } mediaId)
        {
            if (CanvaDesign.Number(picture, "E") > 0)
            {
                context.Warn("Se quitó la transparencia de algunas imágenes (la plantilla no la admite): se ven más intensas.", once: true);
            }

            // El recorte del fondo cubre la página; lo que sobra queda fuera de ella.
            var crop = picture["B"] as JsonObject;
            context.AddImage(mediaId,
                CanvaDesign.Number(crop, "B"), CanvaDesign.Number(crop, "A"),
                CanvaDesign.Number(crop, "D", width / PxToMm), CanvaDesign.Number(crop, "C", height / PxToMm),
                id: "fondo_imagen");
        }
    }

    private static void ImportElement(JsonObject element, Context context)
    {
        var type = CanvaDesign.Text(element, "A?");
        var top = CanvaDesign.Number(element, "A");
        var left = CanvaDesign.Number(element, "B");
        var width = CanvaDesign.Number(element, "D");
        var height = CanvaDesign.Number(element, "C");

        if (Math.Abs(CanvaDesign.Number(element, "E") % 360) > 0.5)
        {
            context.Warn("Se quitó la rotación de algunos elementos (la plantilla no admite elementos girados).", once: true);
        }

        if (CanvaDesign.Number(element, "F") > 0)
        {
            context.Warn("Se quitó la transparencia de algunas imágenes (la plantilla no la admite): se ven más intensas.", once: true);
        }

        switch (type)
        {
            case "I":
                ImportImage(element, left, top, width, height, context);
                break;
            case "K":
                if (element["a"]?["C"] is JsonObject richText)
                {
                    ImportText(richText, left, top, width, height, context);
                }

                break;
            case "J":
                ImportShape(element, left, top, width, height, context);
                break;
            default:
                context.Warn($"Se omitieron elementos que no se reconocen (tipo \"{type}\"), por ejemplo gráficas, tablas, videos o grupos.", once: true);
                break;
        }
    }

    private static void ImportImage(JsonObject element, double left, double top, double width, double height, Context context)
    {
        var fill = element["a"]?["B"] as JsonObject;
        if (MediaRef(fill?["A"]) is not { } mediaId)
        {
            return;
        }

        if (element["a"]?["G"] is JsonValue flip && flip.TryGetValue<bool>(out var flipped) && flipped)
        {
            context.Warn("Se quitó el volteo de algunas imágenes.", once: true);
        }

        // Recorte: la imagen completa mide crop.D × crop.C y empieza en (crop.B, crop.A) dentro del marco.
        var crop = fill?["B"] as JsonObject;
        var cropLeft = CanvaDesign.Number(crop, "B");
        var cropTop = CanvaDesign.Number(crop, "A");
        var cropWidth = CanvaDesign.Number(crop, "D", width);
        var cropHeight = CanvaDesign.Number(crop, "C", height);

        if (cropLeft < -1 || cropTop < -1 || cropWidth > width + 1 || cropHeight > height + 1)
        {
            context.Warn("Algunas imágenes estaban recortadas por su marco; se importaron completas y pueden sobresalir.", once: true);
        }

        context.AddImage(mediaId, left + cropLeft, top + cropTop, cropWidth, cropHeight);
    }

    private static void ImportText(JsonObject richText, double left, double top, double width, double height, Context context)
    {
        var text = string.Concat((richText["A"] as JsonArray ?? []).Select(n => n?.GetValueKind() == JsonValueKind.String ? (string?)n : null)).TrimEnd('\n');
        if (text.Trim().Length == 0)
        {
            return;
        }

        // Estilos: varios objetos que se aplican por rangos; se toma el primer valor de cada propiedad.
        var styles = (richText["C"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        string? Style(string key) => styles.Select(s => CanvaDesign.Text(s, key)).FirstOrDefault(v => v is not null);

        if (styles.Select(s => CanvaDesign.Text(s, "G")).Where(v => v is not null).Distinct().Count() > 1
            || styles.Select(s => CanvaDesign.Text(s, "M")).Where(v => v is not null).Distinct().Count() > 1)
        {
            context.Warn("Algunos textos combinaban varios estilos; se usó el estilo de su primera parte.", once: true);
        }

        if (Style("0") == "uppercase")
        {
            text = text.ToUpper(CultureInfo.GetCultureInfo("es-MX"));
        }

        var fontId = Style("C")?.Split(',')[0];
        var family = fontId is not null && context.Design.Fonts.TryGetValue(fontId, out var name) ? name : null;
        if (family is not null)
        {
            context.Fonts.Add(family);
        }

        var sizePx = double.TryParse(Style("G")?.Replace("px", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var px) ? px : 16;
        var weight = Style("I");

        string value;
        if (context.BindTexts)
        {
            var key = context.FieldNames.For(text);
            context.Sample[key] = text;
            value = $"{{{{data.{key}}}}}";
        }
        else
        {
            value = text;
        }

        context.Add(new TextElementDefinition
        {
            Id = context.NextId("texto"),
            X = Mm(left),
            Y = Mm(top),
            Width = Math.Max(1, Mm(width)),
            Height = Math.Max(1, Mm(height)),
            Value = value,
            FontSize = (float)Math.Round(sizePx * 0.75, 1),
            Bold = weight is "bold" or "semibold" or "extrabold" or "black" or "heavy",
            Italic = Style("J") == "italic" || Style("K") == "italic",
            Color = ParseColor(Style("M")) ?? "#000000",
            Align = Style("c") switch { "center" => "center", "right" or "end" => "right", _ => "left" },
            VerticalAlign = "top",
            FontFamily = family
        });
    }

    private static void ImportShape(JsonObject element, double left, double top, double width, double height, Context context)
    {
        var paths = (element["b"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var viewWidth = CanvaDesign.Number(element["a"] as JsonObject, "D", width);
        var viewHeight = CanvaDesign.Number(element["a"] as JsonObject, "C", height);

        if (paths.Count > 1)
        {
            context.Warn("Las formas con varios trazos se aproximaron con su primer trazo.", once: true);
        }

        if (paths.FirstOrDefault() is { } path)
        {
            var fillNode = path["B"] as JsonObject;
            var fill = fillNode is not null && !(fillNode["A"] is JsonValue on && on.TryGetValue<bool>(out var enabled) && !enabled)
                ? FirstColor(fillNode)
                : null;

            var strokeNode = path["C"] as JsonObject;
            var strokeColor = strokeNode is null ? null : ParseColor(CanvaDesign.Text(strokeNode, "B"));
            var strokeWidth = strokeNode is null ? 0 : CanvaDesign.Number(strokeNode, "A");

            var geometry = CanvaDesign.Text(path, "A") ?? string.Empty;
            var isRect = IsRectangle(geometry, viewWidth, viewHeight);
            var isRound = !isRect && Math.Abs(width - height) < 1 && geometry.IndexOfAny(['C', 'c', 'A', 'a']) >= 0;

            if (!isRect && !isRound)
            {
                context.Warn("Algunas formas (estrellas, flechas, ilustraciones) se aproximaron con un rectángulo.", once: true);
            }

            if (fill is not null || (strokeColor is not null && strokeWidth > 0))
            {
                context.Add(new RectElementDefinition
                {
                    Id = context.NextId("forma"),
                    X = Mm(left),
                    Y = Mm(top),
                    Width = Mm(width),
                    Height = Mm(height),
                    FillColor = fill,
                    BorderColor = strokeWidth > 0 ? strokeColor : null,
                    BorderWidth = strokeColor is not null ? (float)Math.Round(strokeWidth * 0.75, 2) : 0,
                    CornerRadius = isRound ? Mm(width) / 2 : 0
                });
            }
        }

        // Texto escrito dentro de la forma.
        if ((element["f"] as JsonArray)?.FirstOrDefault()?["A"]?["C"] is JsonObject inner)
        {
            ImportText(inner, left, top, width, height, context);
        }
    }

    // ---------------- Utilidades ----------------

    private static string? MediaRef(JsonNode? node) =>
        node is JsonObject obj && CanvaDesign.Text(obj, "A") is { Length: > 0 } id ? id : null;

    private static bool IsRectangle(string path, double width, double height)
    {
        var match = RectanglePath().Match(path.Replace(",", " "));
        return match.Success
               && double.TryParse(match.Groups["w"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)
               && double.TryParse(match.Groups["h"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var h)
               && Math.Abs(w - width) < 0.5 && Math.Abs(h - height) < 0.5;
    }

    [GeneratedRegex(@"^\s*M\s*0\s+0\s*H\s*(?<w>[\d.]+)\s*V\s*(?<h>[\d.]+)\s*H\s*0\s*[zZ]\s*$")]
    private static partial Regex RectanglePath();

    private static string? FirstColor(JsonObject node) =>
        node.Select(p => p.Value is JsonValue v && v.TryGetValue<string>(out var s) ? ParseColor(s) : null).FirstOrDefault(c => c is not null);

    private static string? ParseColor(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var match = HexColor().Match(value.Trim());
        if (!match.Success)
        {
            return null;
        }

        var hex = match.Groups[1].Value;
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(c => $"{c}{c}"));
        }

        return "#" + hex[..6].ToUpperInvariant();
    }

    [GeneratedRegex("^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColor();

    private static float Mm(double px) => (float)Math.Round(px * PxToMm, 2);

    private sealed class Context(CanvaDesign design, IReadOnlyDictionary<string, string?> images, bool bindTexts)
    {
        private readonly HashSet<string> _warned = [];
        private readonly Dictionary<string, int> _ids = [];
        private int _z;

        public CanvaDesign Design { get; } = design;

        public bool BindTexts { get; } = bindTexts;

        public ImportFieldNames FieldNames { get; } = new();

        public List<ElementDefinition> Elements { get; } = [];

        public JsonObject Sample { get; } = [];

        public List<string> Warnings { get; } = [];

        public HashSet<string> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void Add(ElementDefinition element)
        {
            element.ZIndex = _z++;
            Elements.Add(element);
        }

        public void AddImage(string mediaId, double left, double top, double width, double height, string? id = null)
        {
            if (images.GetValueOrDefault(mediaId) is not { } source)
            {
                Warn(Design.Media.TryGetValue(mediaId, out var media) && media.Type == "VECTOR"
                    ? "Se omitieron ilustraciones vectoriales (SVG); agrégalas como PNG en el editor."
                    : "No se pudieron descargar algunas imágenes del diseño; se omitieron.", once: true);
                return;
            }

            Add(new ImageElementDefinition
            {
                Id = id ?? NextId("imagen"),
                X = Mm(left),
                Y = Mm(top),
                Width = Mm(width),
                Height = Mm(height),
                Source = source,
                Fit = "fill"
            });
        }

        public void Warn(string message, bool once = false)
        {
            if (!once || _warned.Add(message))
            {
                Warnings.Add(message);
            }
        }

        public string NextId(string prefix)
        {
            _ids[prefix] = _ids.GetValueOrDefault(prefix) + 1;
            return $"{prefix}_{_ids[prefix]}";
        }
    }
}
