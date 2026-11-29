namespace ACCloud.DocumentStudio.TemplateEngine.Models;

/// <summary>
/// Plantilla de documento organizada en secciones (bandas).
/// Todas las medidas están en milímetros; los tamaños de fuente en puntos.
/// </summary>
public class TemplateDefinition
{
    public const string DocumentKind = "document";
    public const string ImageKind = "image";

    /// <summary>Resolución con la que una plantilla de imagen da su tamaño exacto en píxeles.</summary>
    public const int ImageDpi = 96;

    /// <summary>
    /// document (por defecto): documento de una o varias páginas, salida PDF.
    /// image: una sola página medida en píxeles (a <see cref="ImageDpi"/>), salida PNG por defecto.
    /// </summary>
    public string? Kind { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsImage => string.Equals(Kind, ImageKind, StringComparison.OrdinalIgnoreCase);

    /// <summary>Formato de salida cuando la petición no indica uno.</summary>
    public string DefaultFormat() => IsImage ? "png" : "pdf";

    /// <summary>Píxeles a milímetros a <see cref="ImageDpi"/> (1080 px = 285.75 mm).</summary>
    public static float PixelsToMm(int pixels) => pixels * 25.4f / ImageDpi;

    public PageDefinition Page { get; set; } = new();

    /// <summary>Se repite en cada página.</summary>
    public SectionDefinition? Header { get; set; }

    /// <summary>Secciones del cuerpo, en orden.</summary>
    public IList<SectionDefinition> Sections { get; set; }
        = new List<SectionDefinition>();

    /// <summary>Se repite en cada página.</summary>
    public SectionDefinition? Footer { get; set; }

    /// <summary>
    /// Compatibilidad con el contrato 0.2: elementos sin sección.
    /// Se tratan como una sección de cuerpo previa a <see cref="Sections"/>.
    /// </summary>
    public IList<ElementDefinition> Elements { get; set; }
        = new List<ElementDefinition>();
}
