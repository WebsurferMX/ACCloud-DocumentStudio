using System.Text.Json;

namespace ACCloud.DocumentStudio.Contracts.Documents;

/// <summary>Opciones de entrega comunes a todas las formas de generar.</summary>
public abstract class DocumentOutputOptions
{
    /// <summary>file (por defecto): el archivo en la respuesta | url: JSON con una URL firmada que expira.</summary>
    public string Output { get; set; } = "file";

    /// <summary>Minutos que dura la URL (solo output=url y trabajos asíncronos). Por defecto 60.</summary>
    public int? Expiration { get; set; }

    /// <summary>Nombre del archivo sin extensión.</summary>
    public string? FileName { get; set; }

    /// <summary>Solo PDF: contraseña para abrir el documento (cifrado AES-256).</summary>
    public string? Password { get; set; }

    /// <summary>
    /// Solo PDF: contraseña de propietario, que quita las restricciones.
    /// Si se omite se genera una aleatoria que no se devuelve.
    /// </summary>
    public string? OwnerPassword { get; set; }

    /// <summary>Solo con password: permisos del documento protegido.</summary>
    public PdfPermissionsRequest? Permissions { get; set; }

    /// <summary>Solo PDF: texto al centro de cada página.</summary>
    public WatermarkRequest? Watermark { get; set; }

    /// <summary>Solo en las rutas /async: se llama con POST al terminar.</summary>
    public string? WebhookUrl { get; set; }
}

public sealed class PdfPermissionsRequest
{
    public bool Print { get; set; } = true;

    /// <summary>Copiar o extraer texto e imágenes.</summary>
    public bool Copy { get; set; }

    /// <summary>Editar, anotar, llenar formularios y reordenar páginas.</summary>
    public bool Modify { get; set; }
}

public sealed class WatermarkRequest
{
    public string Text { get; set; } = string.Empty;

    /// <summary>Puntos; por defecto 60.</summary>
    public float? FontSize { get; set; }

    /// <summary>#RRGGBB; por defecto gris.</summary>
    public string? Color { get; set; }

    /// <summary>De 0 a 1; por defecto 0.15.</summary>
    public float? Opacity { get; set; }

    /// <summary>Grados, positivo en sentido horario; por defecto -45.</summary>
    public float? Rotation { get; set; }
}

public sealed class CreateDocumentRequest : DocumentOutputOptions
{
    public Guid TemplateId { get; set; }

    /// <summary>Versión a usar; por defecto la publicada o, si no hay, la más reciente.</summary>
    public int? Version { get; set; }

    /// <summary>Datos del documento; si se omite se usan los datos de prueba de la versión.</summary>
    public JsonElement? Data { get; set; }

    /// <summary>pdf | png. Si se omite: png en plantillas de imagen y pdf en las demás.</summary>
    public string? Format { get; set; }

    /// <summary>Solo png: página a devolver, desde 1.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Solo png: resolución.</summary>
    public int Dpi { get; set; } = 96;
}

/// <summary>Une varios documentos en un solo PDF, en el orden recibido.</summary>
public sealed class MergeDocumentsRequest : DocumentOutputOptions
{
    public List<MergeDocumentItem> Items { get; set; } = new();
}

/// <summary>Cada elemento lleva una plantilla guardada (templateId) o un PDF en base64 (pdf).</summary>
public sealed class MergeDocumentItem
{
    public Guid? TemplateId { get; set; }

    public int? Version { get; set; }

    /// <summary>Si se omite se usan los datos de prueba de la versión.</summary>
    public JsonElement? Data { get; set; }

    /// <summary>PDF existente en base64.</summary>
    public string? Pdf { get; set; }
}
