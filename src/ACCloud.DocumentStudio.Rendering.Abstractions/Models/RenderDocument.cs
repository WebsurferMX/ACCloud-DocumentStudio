namespace ACCloud.DocumentStudio.Rendering.Abstractions.Models;

/// <summary>
/// Documento ya resuelto (sin expresiones), listo para dibujar.
/// Todas las medidas están en milímetros.
/// </summary>
public sealed class RenderDocument
{
    public float PageWidth { get; set; } = 215.9f;

    public float PageHeight { get; set; } = 279.4f;

    public RenderMargin Margin { get; set; } = new(10, 10, 10, 10);

    /// <summary>Se repite en cada página.</summary>
    public RenderBand? Header { get; set; }

    /// <summary>Bandas del cuerpo en orden; QuestPDF las pagina.</summary>
    public List<RenderBand> Body { get; set; } = new();

    /// <summary>Se repite en cada página.</summary>
    public RenderBand? Footer { get; set; }

    /// <summary>Imagen a página completa debajo del contenido (origen ya resuelto).</summary>
    public string? BackgroundImage { get; set; }

    /// <summary>PDF cuyas páginas van debajo de las del documento (solo salida PDF).</summary>
    public string? BackgroundPdf { get; set; }
}
