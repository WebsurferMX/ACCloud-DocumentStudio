using System.Text.Json;
using ACCloud.DocumentStudio.TemplateEngine.Models;

namespace ACCloud.DocumentStudio.Contracts.Editor;

/// <summary>Vista previa de una plantilla sin guardar (la que se está editando).</summary>
public sealed class PreviewRequest
{
    public TemplateDefinition Definition { get; set; } = new();

    /// <summary>Datos de prueba; si se omite se usa un objeto vacío.</summary>
    public JsonElement? Data { get; set; }

    /// <summary>png (por defecto): imagen de una página | pdf: el documento completo.</summary>
    public string Format { get; set; } = "png";

    /// <summary>Solo png: página, desde 1.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Solo png: resolución (36 a 300).</summary>
    public int Dpi { get; set; } = 96;
}
