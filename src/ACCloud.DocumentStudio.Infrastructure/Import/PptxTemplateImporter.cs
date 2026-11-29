using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace ACCloud.DocumentStudio.Infrastructure.Import;

/// <summary>
/// Convierte una diapositiva de PowerPoint en plantilla. Pensado para diseños de
/// Canva descargados como PowerPoint: cuadros de texto, imágenes, rectángulos,
/// elipses, líneas, grupos y fondo. Lo que no se puede representar (rotación,
/// recortes, degradados, tablas, gráficas) se aproxima u omite con un aviso.
/// </summary>
public sealed class PptxTemplateImporter : IPptxTemplateImporter
{
    /// <summary>EMU por milímetro (36 000) y por píxel a 96 dpi (9 525).</summary>
    private const double EmuPerMm = 36000d;
    private const double EmuPerPixel = 9525d;
    private const double EmuPerPoint = 12700d;

    /// <summary>Tamaño máximo de una imagen incrustada (el mismo que acepta el cargador de imágenes).</summary>
    public const int MaxImageBytes = 5 * 1024 * 1024;

    public TemplateImportResult Import(Stream pptx, PptxImportOptions options)
    {
        using var buffer = new MemoryStream();
        pptx.CopyTo(buffer);
        buffer.Position = 0;

        PresentationDocument document;
        try
        {
            document = PresentationDocument.Open(buffer, false);
        }
        catch (Exception ex) when (ex is OpenXmlPackageException or FileFormatException or InvalidDataException or IOException)
        {
            throw new DocumentValidationException("El archivo no es un PowerPoint (.pptx) válido.", ex);
        }

        using (document)
        {
            var presentationPart = document.PresentationPart
                ?? throw new DocumentValidationException("El archivo no contiene una presentación.");
            var presentation = presentationPart.Presentation
                ?? throw new DocumentValidationException("El archivo no contiene una presentación.");

            var slideIds = presentation.SlideIdList?.Elements<P.SlideId>().ToList() ?? [];
            if (slideIds.Count == 0)
            {
                throw new DocumentValidationException("La presentación no tiene diapositivas.");
            }

            if (options.Slide < 1 || options.Slide > slideIds.Count)
            {
                throw new DocumentValidationException(
                    $"La diapositiva {options.Slide} no existe; la presentación tiene {slideIds.Count}.");
            }

            var slidePart = (SlidePart)presentationPart.GetPartById(slideIds[options.Slide - 1].RelationshipId!.Value!);
            var context = new Context(slidePart, ThemeColors(presentationPart), options.BindTexts);

            var size = presentation.SlideSize;
            var widthEmu = (double)(size?.Cx?.Value ?? 12192000);
            var heightEmu = (double)(size?.Cy?.Value ?? 6858000);
            var image = !string.Equals(options.Kind, TemplateDefinition.DocumentKind, StringComparison.OrdinalIgnoreCase);

            // En una plantilla de imagen el tamaño se redondea a píxeles enteros.
            var pageWidth = image ? TemplateDefinition.PixelsToMm((int)Math.Round(widthEmu / EmuPerPixel)) : Mm(widthEmu);
            var pageHeight = image ? TemplateDefinition.PixelsToMm((int)Math.Round(heightEmu / EmuPerPixel)) : Mm(heightEmu);

            var page = new PageDefinition
            {
                Width = pageWidth,
                Height = pageHeight,
                Margin = new MarginDefinition { Top = 0, Right = 0, Bottom = 0, Left = 0 }
            };

            ImportBackground(slidePart, page, context, pageWidth, pageHeight);

            var tree = slidePart.Slide?.CommonSlideData?.ShapeTree;
            if (tree is not null)
            {
                Walk(tree, Transform.Identity, context);
            }

            if (context.Fonts.Count > 0)
            {
                context.Warn(
                    $"El diseño usa las fuentes {string.Join(", ", context.Fonts.Order())}. " +
                    "Las que no estén instaladas en el servidor se dibujan con la fuente predeterminada.");
            }

            if (slideIds.Count > 1)
            {
                context.Warn($"La presentación tiene {slideIds.Count} diapositivas; se importó la {options.Slide}.");
            }

            var definition = new TemplateDefinition
            {
                Kind = image ? TemplateDefinition.ImageKind : TemplateDefinition.DocumentKind,
                Page = page,
                Sections =
                [
                    new SectionDefinition { Name = "diseño", Height = pageHeight, Elements = context.Elements }
                ]
            };

            return new TemplateImportResult(definition, context.Sample, context.Warnings, slideIds.Count);
        }
    }

    // ---------------- Recorrido ----------------

    private static void Walk(OpenXmlCompositeElement container, Transform transform, Context context)
    {
        foreach (var child in container.ChildElements)
        {
            switch (child)
            {
                case P.Shape shape:
                    ImportShape(shape, transform, context);
                    break;
                case P.Picture picture:
                    ImportPicture(picture, transform, context);
                    break;
                case P.ConnectionShape connection:
                    ImportLine(connection.ShapeProperties, transform, context);
                    break;
                case P.GroupShape group:
                    var groupTransform = group.GroupShapeProperties?.TransformGroup;
                    Walk(group, groupTransform is null ? transform : transform.Then(groupTransform), context);
                    break;
                case P.GraphicFrame:
                    context.Warn("Se omitieron tablas o gráficas: no tienen equivalente en la plantilla.", once: true);
                    break;
            }
        }
    }

    private static void ImportShape(P.Shape shape, Transform transform, Context context)
    {
        var properties = shape.ShapeProperties;
        var box = Box(properties?.Transform2D, transform, context);
        if (box is null)
        {
            context.Warn("Se omitió un elemento sin posición propia (hereda su lugar del diseño de la diapositiva).", once: true);
            return;
        }

        var geometry = properties?.GetFirstChild<A.PresetGeometry>()?.Preset?.InnerText ?? "rect";

        if (geometry is "line" or "straightConnector1")
        {
            ImportLine(properties, transform, context);
            return;
        }

        // Relleno de imagen dentro de una forma.
        if (properties?.GetFirstChild<A.BlipFill>() is { } blipFill)
        {
            AddImage(blipFill.Blip, box.Value, context, cropped: blipFill.SourceRectangle is not null);
        }
        else
        {
            var fill = FillColor(properties, context);
            var (borderColor, borderWidth) = Outline(properties?.GetFirstChild<A.Outline>(), context);

            if (fill is not null || borderWidth > 0)
            {
                var (x, y, w, h) = box.Value;
                var radius = geometry switch
                {
                    "ellipse" => Math.Min(w, h) / 2,
                    "roundRect" => Math.Min(w, h) * RoundRectRatio(properties),
                    _ => 0f
                };

                if (geometry == "ellipse" && Math.Abs(w - h) > 0.5f)
                {
                    context.Warn("Una elipse no circular se dibujó como rectángulo redondeado.", once: true);
                }
                else if (geometry is not ("rect" or "ellipse" or "roundRect"))
                {
                    context.Warn($"La forma \"{geometry}\" se aproximó con un rectángulo.", once: true);
                }

                context.Add(new RectElementDefinition
                {
                    Id = context.NextId("forma"),
                    X = x, Y = y, Width = w, Height = h,
                    FillColor = fill,
                    BorderColor = borderWidth > 0 ? borderColor : null,
                    BorderWidth = borderWidth,
                    CornerRadius = radius
                });
            }
        }

        if (shape.TextBody is { } body)
        {
            ImportText(body, box.Value, context);
        }
    }

    private static void ImportText(P.TextBody body, (float X, float Y, float W, float H) box, Context context)
    {
        var paragraphs = body.Elements<A.Paragraph>().ToList();
        var lines = paragraphs.Select(ParagraphText).ToList();

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var content = string.Join("\n", lines);
        if (content.Trim().Length == 0)
        {
            return;
        }

        var runs = paragraphs.SelectMany(p => p.Elements<A.Run>()).Where(r => r.Text?.Text.Length > 0).ToList();
        var first = runs.FirstOrDefault()?.RunProperties;
        if (runs.Select(r => StyleKey(r.RunProperties)).Distinct().Count() > 1)
        {
            context.Warn("Algunos textos combinaban varios estilos; se usó el estilo de su primera parte.", once: true);
        }

        var bodyProperties = body.BodyProperties;
        var scale = (bodyProperties?.GetFirstChild<A.NormalAutoFit>()?.FontScale?.Value ?? 100000) / 100000f;
        var fontSize = (first?.FontSize?.Value ?? 1800) / 100f * scale;

        // Márgenes internos del cuadro (por defecto 0.1" a los lados y 0.05" arriba y abajo).
        var left = Mm(bodyProperties?.LeftInset?.Value ?? 91440);
        var right = Mm(bodyProperties?.RightInset?.Value ?? 91440);
        var top = Mm(bodyProperties?.TopInset?.Value ?? 45720);
        var bottom = Mm(bodyProperties?.BottomInset?.Value ?? 45720);
        var (x, y, w, h) = box;

        var align = paragraphs.FirstOrDefault()?.ParagraphProperties?.Alignment?.InnerText switch
        {
            "ctr" => "center",
            "r" => "right",
            _ => "left"
        };

        var verticalAlign = bodyProperties?.Anchor?.InnerText switch
        {
            "ctr" => "middle",
            "b" => "bottom",
            _ => "top"
        };

        string value;
        if (context.BindTexts)
        {
            var key = context.FieldName(content);
            context.Sample[key] = content;
            value = $"{{{{data.{key}}}}}";
        }
        else
        {
            value = content;
        }

        var color = first?.GetFirstChild<A.SolidFill>() is { } solid ? Color(solid, context) : null;
        var fontFamily = first?.GetFirstChild<A.LatinFont>()?.Typeface?.Value is { Length: > 0 } font && !font.StartsWith('+')
            ? font
            : null;

        if (fontFamily is not null)
        {
            context.Fonts.Add(fontFamily);
        }

        context.Add(new TextElementDefinition
        {
            Id = context.NextId("texto"),
            X = x + left,
            Y = y + top,
            Width = Math.Max(1, w - left - right),
            Height = Math.Max(1, h - top - bottom),
            Value = value,
            FontSize = (float)Math.Round(fontSize, 1),
            Bold = first?.Bold?.Value ?? false,
            Italic = first?.Italic?.Value ?? false,
            Color = color ?? "#000000",
            Align = align,
            VerticalAlign = verticalAlign,
            FontFamily = fontFamily
        });
    }

    private static void ImportPicture(P.Picture picture, Transform transform, Context context)
    {
        var box = Box(picture.ShapeProperties?.Transform2D, transform, context);
        if (box is null)
        {
            return;
        }

        var blipFill = picture.BlipFill;
        AddImage(blipFill?.Blip, box.Value, context, cropped: blipFill?.SourceRectangle is { } crop && IsCropped(crop));
    }

    private static void ImportLine(P.ShapeProperties? properties, Transform transform, Context context)
    {
        var box = Box(properties?.Transform2D, transform, context);
        if (box is null)
        {
            return;
        }

        var (x, y, w, h) = box.Value;
        var (color, width) = Outline(properties?.GetFirstChild<A.Outline>(), context);

        if (w > 0.5f && h > 0.5f)
        {
            context.Warn("Las líneas diagonales se convirtieron en horizontales o verticales.", once: true);
        }

        context.Add(new LineElementDefinition
        {
            Id = context.NextId("linea"),
            X = x, Y = y,
            Width = Math.Max(w, 0.1f),
            Height = Math.Max(h, 0.1f),
            Color = color ?? "#000000",
            Thickness = width > 0 ? width : 1
        });
    }

    private static void ImportBackground(SlidePart slidePart, PageDefinition page, Context context, float width, float height)
    {
        // Fondo de la diapositiva; si no tiene, el de su diseño o su patrón.
        var background = slidePart.Slide?.CommonSlideData?.Background
            ?? slidePart.SlideLayoutPart?.SlideLayout?.CommonSlideData?.Background
            ?? slidePart.SlideLayoutPart?.SlideMasterPart?.SlideMaster?.CommonSlideData?.Background;
        var properties = background?.BackgroundProperties;

        if (properties is null)
        {
            if (background?.BackgroundStyleReference is not null)
            {
                context.Warn("El fondo usa un estilo del tema que no se importó; revisa el color de fondo.", once: true);
            }

            return;
        }

        if (properties.GetFirstChild<A.BlipFill>() is { } blip)
        {
            var source = context.ImageSource(blip.Blip);
            if (source is not null)
            {
                page.Background = source;
            }

            return;
        }

        var color = properties.GetFirstChild<A.SolidFill>() is { } solid
            ? Color(solid, context)
            : properties.GetFirstChild<A.GradientFill>() is { } gradient
                ? GradientColor(gradient, context)
                : null;

        if (color is not null)
        {
            context.Add(new RectElementDefinition
            {
                Id = "fondo",
                X = 0, Y = 0, Width = width, Height = height,
                FillColor = color,
                BorderColor = null,
                BorderWidth = 0
            });
        }
    }

    private static void AddImage(A.Blip? blip, (float X, float Y, float W, float H) box, Context context, bool cropped)
    {
        var source = context.ImageSource(blip);
        if (source is null)
        {
            return;
        }

        if (cropped)
        {
            context.Warn("Algunas imágenes estaban recortadas en el diseño; se importaron completas y estiradas a su recuadro.", once: true);
        }

        context.Add(new ImageElementDefinition
        {
            Id = context.NextId("imagen"),
            X = box.X, Y = box.Y, Width = box.W, Height = box.H,
            Source = source,
            Fit = "fill"
        });
    }

    // ---------------- Geometría ----------------

    private static (float X, float Y, float W, float H)? Box(A.Transform2D? xfrm, Transform transform, Context context)
    {
        if (xfrm?.Offset is null || xfrm.Extents is null)
        {
            return null;
        }

        if ((xfrm.Rotation?.Value ?? 0) % 21600000 != 0)
        {
            context.Warn("Se quitó la rotación de algunos elementos (la plantilla no admite elementos girados).", once: true);
        }

        var (x, y, w, h) = transform.Apply(
            xfrm.Offset.X?.Value ?? 0,
            xfrm.Offset.Y?.Value ?? 0,
            xfrm.Extents.Cx?.Value ?? 0,
            xfrm.Extents.Cy?.Value ?? 0);

        return (Mm(x), Mm(y), Mm(w), Mm(h));
    }

    private static float RoundRectRatio(P.ShapeProperties? properties)
    {
        // adj del rectángulo redondeado, en cienmilésimas del lado menor (por defecto 16 667).
        var guide = properties?.GetFirstChild<A.PresetGeometry>()?.AdjustValueList?.Elements<A.ShapeGuide>().FirstOrDefault();
        var formula = guide?.Formula?.Value;

        if (formula is not null && formula.StartsWith("val ", StringComparison.Ordinal)
            && double.TryParse(formula[4..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var adj))
        {
            return (float)Math.Clamp(adj / 100000d, 0, 0.5);
        }

        return 0.16667f;
    }

    private static bool IsCropped(A.SourceRectangle crop) =>
        (crop.Left?.Value ?? 0) != 0 || (crop.Top?.Value ?? 0) != 0 || (crop.Right?.Value ?? 0) != 0 || (crop.Bottom?.Value ?? 0) != 0;

    private static float Mm(double emu) => (float)Math.Round(emu / EmuPerMm, 2);

    /// <summary>Transformación acumulada de los grupos: del espacio de los hijos al de la diapositiva.</summary>
    private sealed record Transform(double OffsetX, double OffsetY, double ScaleX, double ScaleY)
    {
        public static readonly Transform Identity = new(0, 0, 1, 1);

        public (double X, double Y, double W, double H) Apply(double x, double y, double w, double h) =>
            (OffsetX + x * ScaleX, OffsetY + y * ScaleY, w * ScaleX, h * ScaleY);

        public Transform Then(A.TransformGroup group)
        {
            double offX = group.Offset?.X?.Value ?? 0, offY = group.Offset?.Y?.Value ?? 0;
            double extX = group.Extents?.Cx?.Value ?? 0, extY = group.Extents?.Cy?.Value ?? 0;
            double chOffX = group.ChildOffset?.X?.Value ?? 0, chOffY = group.ChildOffset?.Y?.Value ?? 0;
            double chExtX = group.ChildExtents?.Cx?.Value ?? 0, chExtY = group.ChildExtents?.Cy?.Value ?? 0;

            var sx = chExtX > 0 ? extX / chExtX : 1;
            var sy = chExtY > 0 ? extY / chExtY : 1;

            // hijo → grupo: offX + (x - chOffX) * sx; luego grupo → padre con esta transformación.
            return new Transform(
                OffsetX + (offX - chOffX * sx) * ScaleX,
                OffsetY + (offY - chOffY * sy) * ScaleY,
                ScaleX * sx,
                ScaleY * sy);
        }
    }

    // ---------------- Colores y texto ----------------

    private static string? FillColor(P.ShapeProperties? properties, Context context)
    {
        if (properties is null || properties.GetFirstChild<A.NoFill>() is not null)
        {
            return null;
        }

        if (properties.GetFirstChild<A.SolidFill>() is { } solid)
        {
            return Color(solid, context);
        }

        return properties.GetFirstChild<A.GradientFill>() is { } gradient ? GradientColor(gradient, context) : null;
    }

    private static string? GradientColor(A.GradientFill gradient, Context context)
    {
        context.Warn("Los degradados se reemplazaron por su primer color.", once: true);
        var stop = gradient.GradientStopList?.Elements<A.GradientStop>().FirstOrDefault();
        return stop is null ? null : ColorOf(stop, context);
    }

    private static (string? Color, float Width) Outline(A.Outline? outline, Context context)
    {
        if (outline is null || outline.GetFirstChild<A.NoFill>() is not null)
        {
            return (null, 0);
        }

        var color = outline.GetFirstChild<A.SolidFill>() is { } solid ? Color(solid, context) : null;
        if (color is null)
        {
            return (null, 0);
        }

        var width = (float)Math.Round((outline.Width?.Value ?? 12700) / EmuPerPoint, 2);
        return (color, width);
    }

    private static string? Color(A.SolidFill fill, Context context) => ColorOf(fill, context);

    private static string? ColorOf(OpenXmlElement parent, Context context)
    {
        if (parent.GetFirstChild<A.RgbColorModelHex>()?.Val?.Value is { Length: 6 } hex)
        {
            return "#" + hex.ToUpperInvariant();
        }

        if (parent.GetFirstChild<A.SchemeColor>()?.Val?.InnerText is { } scheme
            && context.Theme.TryGetValue(scheme, out var themed))
        {
            return themed;
        }

        if (parent.GetFirstChild<A.PresetColor>()?.Val?.InnerText is { } preset)
        {
            return preset switch
            {
                "white" => "#FFFFFF",
                "black" => "#000000",
                _ => null
            };
        }

        return null;
    }

    private static Dictionary<string, string> ThemeColors(PresentationPart presentation)
    {
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        var scheme = presentation.SlideMasterParts.FirstOrDefault()?.ThemePart?.Theme?.ThemeElements?.ColorScheme;
        if (scheme is null)
        {
            return colors;
        }

        void Set(string name, OpenXmlElement? element)
        {
            var hex = element?.GetFirstChild<A.RgbColorModelHex>()?.Val?.Value
                      ?? element?.GetFirstChild<A.SystemColor>()?.LastColor?.Value;
            if (hex is { Length: 6 })
            {
                colors[name] = "#" + hex.ToUpperInvariant();
            }
        }

        Set("dk1", scheme.Dark1Color);
        Set("lt1", scheme.Light1Color);
        Set("dk2", scheme.Dark2Color);
        Set("lt2", scheme.Light2Color);
        Set("accent1", scheme.Accent1Color);
        Set("accent2", scheme.Accent2Color);
        Set("accent3", scheme.Accent3Color);
        Set("accent4", scheme.Accent4Color);
        Set("accent5", scheme.Accent5Color);
        Set("accent6", scheme.Accent6Color);

        // Alias habituales del mapa de colores.
        if (colors.TryGetValue("dk1", out var dk1)) colors["tx1"] = dk1;
        if (colors.TryGetValue("lt1", out var lt1)) colors["bg1"] = lt1;
        if (colors.TryGetValue("dk2", out var dk2)) colors["tx2"] = dk2;
        if (colors.TryGetValue("lt2", out var lt2)) colors["bg2"] = lt2;

        return colors;
    }

    private static string ParagraphText(A.Paragraph paragraph)
    {
        var text = new StringBuilder();
        foreach (var child in paragraph.ChildElements)
        {
            switch (child)
            {
                case A.Run run:
                    text.Append(run.Text?.Text);
                    break;
                case A.Break:
                    text.Append('\n');
                    break;
                case A.Field field:
                    text.Append(field.Text?.Text);
                    break;
            }
        }

        return text.ToString();
    }

    private static string StyleKey(A.RunProperties? properties) =>
        properties is null
            ? string.Empty
            : $"{properties.FontSize?.Value}|{properties.Bold?.Value}|{properties.Italic?.Value}|"
              + $"{properties.GetFirstChild<A.SolidFill>()?.InnerXml}|{properties.GetFirstChild<A.LatinFont>()?.Typeface?.Value}";

    // ---------------- Estado de la conversión ----------------

    private sealed class Context(SlidePart slide, Dictionary<string, string> theme, bool bindTexts)
    {
        private readonly HashSet<string> _warned = [];
        private readonly ImportFieldNames _fields = new();
        private readonly Dictionary<string, int> _ids = [];
        private int _z;

        public Dictionary<string, string> Theme { get; } = theme;

        public bool BindTexts { get; } = bindTexts;

        public List<ElementDefinition> Elements { get; } = [];

        public JsonObject Sample { get; } = [];

        public List<string> Warnings { get; } = [];

        public HashSet<string> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void Add(ElementDefinition element)
        {
            element.ZIndex = _z++;
            Elements.Add(element);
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

        /// <summary>Nombre de campo a partir de las primeras palabras del texto: "Gran venta" → gran_venta.</summary>
        public string FieldName(string text) => _fields.For(text);

        /// <summary>Imagen incrustada como data URI; null (con aviso) si falta o no es PNG, JPG o GIF.</summary>
        public string? ImageSource(A.Blip? blip)
        {
            var id = blip?.Embed?.Value;
            if (id is null)
            {
                Warn("Se omitió una imagen enlazada (no incrustada en el archivo).", once: true);
                return null;
            }

            if (slide.GetPartById(id) is not ImagePart part)
            {
                return null;
            }

            var contentType = part.ContentType;
            if (contentType is not ("image/png" or "image/jpeg" or "image/gif"))
            {
                Warn($"Se omitieron imágenes en formato {contentType}; usa PNG o JPG.", once: true);
                return null;
            }

            using var stream = part.GetStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            if (memory.Length > MaxImageBytes)
            {
                Warn($"Se omitieron imágenes de más de {MaxImageBytes / 1024 / 1024} MB.", once: true);
                return null;
            }

            return $"data:{contentType};base64,{Convert.ToBase64String(memory.ToArray())}";
        }
    }
}
