using System.Text.Json;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Contracts.Templates;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers.V1;

/// <summary>Plantillas guardadas en la base, con historial de versiones.</summary>
[ApiController]
[Route("api/v1/templates")]
public sealed class TemplatesController : ControllerBase
{
    private readonly ITemplateService _templates;

    public TemplatesController(ITemplateService templates)
    {
        _templates = templates;
    }

    /// <summary>Crea una plantilla (versión 1).</summary>
    [HttpPost]
    public async Task<ActionResult<TemplateDetailResponse>> Create(
        [FromBody] CreateTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _templates.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Tamaño máximo del archivo .pptx a importar.</summary>
    public const long MaxImportBytes = 30 * 1024 * 1024;

    /// <summary>
    /// Crea una plantilla a partir de una diapositiva de PowerPoint, por ejemplo un diseño
    /// de Canva descargado como PowerPoint. Formulario multipart: file (.pptx), name,
    /// kind (image | document; por defecto image), slide (desde 1) y bindTexts
    /// (por defecto true: cada texto se vuelve un campo de datos).
    /// </summary>
    [HttpPost("import/pptx")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImportBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportBytes + 1024 * 1024)]
    public async Task<ActionResult<ImportedTemplateResponse>> ImportPptx(
        IFormFile? file,
        [FromForm] string? name,
        [FromForm] string? kind,
        [FromForm] int? slide,
        [FromForm] bool? bindTexts,
        [FromServices] IPptxTemplateImporter importer,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new DocumentValidationException("Falta el archivo: envíalo en el campo 'file' del formulario.");
        }

        if (file.Length > MaxImportBytes)
        {
            throw new DocumentValidationException($"El archivo no puede pesar más de {MaxImportBytes / 1024 / 1024} MB.");
        }

        var resolvedKind = ResolveImportKind(kind);

        TemplateImportResult result;
        await using (var stream = file.OpenReadStream())
        {
            result = importer.Import(stream, new PptxImportOptions(slide ?? 1, resolvedKind, bindTexts ?? true));
        }

        var fallbackName = Path.GetFileNameWithoutExtension(file.FileName);
        return await CreateImportedAsync(
            result,
            string.IsNullOrWhiteSpace(name) ? fallbackName : name,
            $"Importada de '{file.FileName}' (diapositiva {slide ?? 1}).",
            cancellationToken);
    }

    /// <summary>
    /// Crea una plantilla a partir del enlace de vista pública de un diseño de Canva
    /// (canva.link/… o canva.com/design/…/view). No es una API oficial de Canva: lee los
    /// datos de su página pública y puede dejar de funcionar si Canva la cambia. La vía
    /// estable es <c>import/pptx</c> con el diseño descargado como PowerPoint.
    /// </summary>
    [HttpPost("import/canva-link")]
    public async Task<ActionResult<ImportedTemplateResponse>> ImportCanvaLink(
        [FromBody] ImportCanvaLinkRequest request,
        [FromServices] ICanvaLinkImporter importer,
        CancellationToken cancellationToken)
    {
        var options = new CanvaLinkImportOptions(request.Page ?? 1, ResolveImportKind(request.Kind), request.BindTexts ?? true);
        var result = await importer.ImportAsync(request.Url, options, cancellationToken);

        return await CreateImportedAsync(
            result,
            string.IsNullOrWhiteSpace(request.Name) ? result.Title : request.Name,
            $"Importada de Canva (página {options.Page}).",
            cancellationToken);
    }

    private static string ResolveImportKind(string? kind)
    {
        var resolved = string.IsNullOrWhiteSpace(kind) ? TemplateDefinition.ImageKind : kind.Trim().ToLowerInvariant();
        return resolved is TemplateDefinition.ImageKind or TemplateDefinition.DocumentKind
            ? resolved
            : throw new DocumentValidationException("kind debe ser 'image' o 'document'.");
    }

    private async Task<ActionResult<ImportedTemplateResponse>> CreateImportedAsync(
        TemplateImportResult result,
        string? name,
        string description,
        CancellationToken cancellationToken)
    {
        var created = await _templates.CreateAsync(
            new CreateTemplateRequest
            {
                Name = string.IsNullOrWhiteSpace(name) ? "Diseño importado" : name.Trim(),
                Description = description,
                Definition = result.Definition,
                SampleData = JsonSerializer.SerializeToElement(result.SampleData)
            },
            cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = created.Id }, new ImportedTemplateResponse
        {
            Template = created,
            Warnings = result.Warnings,
            SlideCount = result.SlideCount
        });
    }

    /// <summary>Crea una plantilla copiando una de las incluidas (p. ej. cfdi-factura).</summary>
    [HttpPost("from-builtin")]
    public async Task<ActionResult<TemplateDetailResponse>> CreateFromBuiltIn(
        [FromBody] CreateFromBuiltInRequest request,
        [FromServices] BuiltInTemplateProvider builtIn,
        CancellationToken cancellationToken)
    {
        var created = await _templates.CreateAsync(
            new CreateTemplateRequest
            {
                Name = string.IsNullOrWhiteSpace(request.Name) ? request.BuiltIn : request.Name,
                Description = request.Description ?? $"Creada a partir de la plantilla incluida '{request.BuiltIn}'.",
                Definition = builtIn.Get(request.BuiltIn),
                // Sin datos en la petición, los de la plantilla incluida (para el editor y la vista previa).
                SampleData = request.SampleData ?? builtIn.GetSampleData(request.BuiltIn)
            },
            cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Lista plantillas (más recientes primero).</summary>
    [HttpGet]
    public Task<PagedResponse<TemplateSummaryResponse>> List(
        [FromQuery] string? search,
        [FromQuery] bool includeArchived = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        return _templates.ListAsync(search, includeArchived, page, pageSize, cancellationToken);
    }

    /// <summary>Plantilla con la definición de su versión más reciente.</summary>
    [HttpGet("{id:guid}")]
    public Task<TemplateDetailResponse> Get(Guid id, CancellationToken cancellationToken)
    {
        return _templates.GetAsync(id, cancellationToken);
    }

    /// <summary>Renombra y/o guarda una versión nueva (si se envía definition o sampleData).</summary>
    [HttpPut("{id:guid}")]
    public Task<TemplateDetailResponse> Update(
        Guid id,
        [FromBody] UpdateTemplateRequest request,
        CancellationToken cancellationToken)
    {
        return _templates.UpdateAsync(id, request, cancellationToken);
    }

    /// <summary>Archiva la plantilla (eliminación lógica).</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
    {
        await _templates.ArchiveAsync(id, cancellationToken);

        return NoContent();
    }

    /// <summary>Publica una versión: será la que se use al generar si no se indica otra.</summary>
    [HttpPost("{id:guid}/publish")]
    public Task<TemplateDetailResponse> Publish(
        Guid id,
        [FromBody] PublishTemplateRequest? request,
        CancellationToken cancellationToken)
    {
        return _templates.PublishAsync(id, request?.Version, cancellationToken);
    }

    /// <summary>Quita la versión publicada: se generará con la más reciente.</summary>
    [HttpPost("{id:guid}/unpublish")]
    public Task<TemplateDetailResponse> Unpublish(Guid id, CancellationToken cancellationToken)
    {
        return _templates.UnpublishAsync(id, cancellationToken);
    }

    /// <summary>Historial de versiones.</summary>
    [HttpGet("{id:guid}/versions")]
    public Task<IReadOnlyList<TemplateVersionSummaryResponse>> Versions(Guid id, CancellationToken cancellationToken)
    {
        return _templates.ListVersionsAsync(id, cancellationToken);
    }

    /// <summary>Definición y datos de prueba de una versión.</summary>
    [HttpGet("{id:guid}/versions/{version:int}")]
    public Task<TemplateVersionResponse> Version(Guid id, int version, CancellationToken cancellationToken)
    {
        return _templates.GetVersionAsync(id, version, cancellationToken);
    }

    /// <summary>Crea una versión nueva igual a una anterior.</summary>
    [HttpPost("{id:guid}/versions/{version:int}/restore")]
    public Task<TemplateDetailResponse> Restore(Guid id, int version, CancellationToken cancellationToken)
    {
        return _templates.RestoreVersionAsync(id, version, cancellationToken);
    }
}
