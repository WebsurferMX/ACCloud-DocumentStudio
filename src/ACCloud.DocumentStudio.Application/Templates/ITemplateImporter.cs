using System.Text.Json.Nodes;
using ACCloud.DocumentStudio.TemplateEngine.Models;

namespace ACCloud.DocumentStudio.Application.Templates;

/// <summary>Opciones para convertir una diapositiva de PowerPoint en plantilla.</summary>
/// <param name="Slide">Diapositiva a importar, desde 1.</param>
/// <param name="Kind"><c>image</c> (salida PNG) o <c>document</c> (salida PDF).</param>
/// <param name="BindTexts">
/// true: cada texto se vuelve un campo <c>{{data.…}}</c> y su contenido original
/// queda en los datos de prueba. false: los textos quedan fijos.
/// </param>
public sealed record PptxImportOptions(int Slide = 1, string Kind = TemplateDefinition.ImageKind, bool BindTexts = true);

/// <summary>Plantilla resultante, sus datos de prueba y lo que no se pudo convertir.</summary>
public sealed record TemplateImportResult(
    TemplateDefinition Definition,
    JsonObject SampleData,
    IReadOnlyList<string> Warnings,
    int SlideCount,
    string? Title = null);

/// <summary>Opciones para importar un diseño desde su enlace público de Canva.</summary>
/// <param name="Page">Página del diseño, desde 1.</param>
public sealed record CanvaLinkImportOptions(int Page = 1, string Kind = TemplateDefinition.ImageKind, bool BindTexts = true);

/// <summary>
/// Importa un diseño a partir de su enlace de vista pública de Canva (canva.link/… o
/// canva.com/design/…/view). No es una API oficial: lee los datos que la página
/// pública de Canva incluye para dibujar el diseño, y puede dejar de funcionar si
/// Canva cambia esa página.
/// </summary>
public interface ICanvaLinkImporter
{
    /// <summary>
    /// Lanza DocumentValidationException si el enlace no es de Canva, el diseño no es
    /// público o su contenido no se reconoce.
    /// </summary>
    Task<TemplateImportResult> ImportAsync(string url, CanvaLinkImportOptions options, CancellationToken cancellationToken = default);
}

/// <summary>
/// Convierte una diapositiva de un archivo .pptx (por ejemplo, un diseño de Canva
/// descargado como PowerPoint) en una plantilla: textos, imágenes, formas y fondo.
/// </summary>
public interface IPptxTemplateImporter
{
    /// <summary>Lanza DocumentValidationException si el archivo no es un .pptx válido.</summary>
    TemplateImportResult Import(Stream pptx, PptxImportOptions options);
}
