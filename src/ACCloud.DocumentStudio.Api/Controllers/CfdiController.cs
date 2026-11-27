using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Contracts.Cfdi;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Cfdi;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers;

/// <summary>
/// Representación impresa de CFDI. Acepta el XML dentro de un JSON
/// (application/json) o directo en el body (application/xml).
/// </summary>
[ApiController]
[Route("api/cfdi")]
public sealed class CfdiController : ControllerBase
{
    public const string DefaultTemplate = "cfdi-factura";

    private readonly IDocumentGenerator _generator;
    private readonly BuiltInTemplateProvider _builtIn;
    private readonly IPdfOperations _pdf;

    public CfdiController(
        IDocumentGenerator generator,
        BuiltInTemplateProvider builtIn,
        IPdfOperations pdf)
    {
        _generator = generator;
        _builtIn = builtIn;
        _pdf = pdf;
    }

    /// <summary>Plantilla incluida según el tipo de comprobante, cuando la petición no indica otra.</summary>
    public static string TemplateFor(string? tipoDeComprobante) => tipoDeComprobante switch
    {
        "E" => "cfdi-nota-credito",
        "P" => "cfdi-pago",
        "N" => "cfdi-nomina",
        "T" => "cfdi-traslado",
        _ => DefaultTemplate
    };

    /// <summary>
    /// Convierte el XML al JSON que reciben las plantillas (útil para diseñar).
    /// También acepta el XML directo con Content-Type application/xml.
    /// </summary>
    [HttpPost("data")]
    [Consumes("application/json")]
    public ActionResult<JsonObject> Data([FromBody] CfdiDataRequest request)
    {
        return CfdiXmlConverter.Convert(request.Xml);
    }

    /// <summary>Igual que el anterior, con el XML directo en el body.</summary>
    /// <remarks>Oculto en Swagger: OpenAPI no admite dos acciones con el mismo método y ruta.</remarks>
    [HttpPost("data")]
    [Consumes("application/xml", "text/xml")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<ActionResult<JsonObject>> DataFromXml(CancellationToken cancellationToken)
    {
        return CfdiXmlConverter.Convert(await ReadBodyAsync(cancellationToken));
    }

    /// <summary>
    /// Genera el PDF del CFDI. Plantilla: templateId (guardada), template (en la
    /// petición) o templateName (incluida). Sin ninguna, la incluida que corresponde
    /// al tipo de comprobante: factura (I), nota de crédito (E), pago (P), nómina (N) o traslado (T).
    /// Con attachXml el XML va incrustado en el PDF.
    /// También acepta el XML directo con Content-Type application/xml y la
    /// plantilla por query: ?templateId=&amp;version= o ?template=.
    /// </summary>
    [HttpPost("render")]
    [Consumes("application/json")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Render(
        [FromBody] CfdiRenderRequest request,
        CancellationToken cancellationToken)
    {
        TemplateDefinition? template = null;

        if (request.TemplateId is { } templateId)
        {
            template = await StoredTemplateAsync(templateId, request.Version, cancellationToken);
        }
        else if (request.Template is not null || request.TemplateName is not null)
        {
            template = request.Template ?? _builtIn.Get(request.TemplateName!);
        }

        return await RenderAsync(request.Xml, template, request.AttachXml, cancellationToken);
    }

    /// <summary>
    /// Genera el PDF con el XML directo en el body. Plantilla por query:
    /// templateId (+ version) o template (incluida).
    /// </summary>
    [HttpPost("render")]
    [Consumes("application/xml", "text/xml")]
    [Produces("application/pdf")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> RenderFromXml(
        [FromQuery] Guid? templateId,
        [FromQuery] int? version,
        [FromQuery] string? template,
        [FromQuery] bool attachXml = false,
        CancellationToken cancellationToken = default)
    {
        var xml = await ReadBodyAsync(cancellationToken);

        var definition = templateId is { } id
            ? await StoredTemplateAsync(id, version, cancellationToken)
            : template is null ? null : _builtIn.Get(template);

        return await RenderAsync(xml, definition, attachXml, cancellationToken);
    }

    private async Task<IActionResult> RenderAsync(
        string xml,
        TemplateDefinition? template,
        bool attachXml,
        CancellationToken cancellationToken)
    {
        var data = CfdiXmlConverter.Convert(xml);
        var uuid = data["timbre"]?["uuid"]?.GetValue<string>();
        var name = string.IsNullOrEmpty(uuid) ? "cfdi" : uuid;

        template ??= _builtIn.Get(TemplateFor(data["tipoDeComprobante"]?.GetValue<string>()));

        var document = await _generator.GenerateAsync(
            template,
            JsonSerializer.SerializeToElement(data),
            "pdf",
            name,
            cancellationToken: cancellationToken);

        var content = attachXml
            ? _pdf.Process(
                [document.Content],
                new PdfProcessingOptions(Attachments: [new PdfAttachment($"{name}.xml", Encoding.UTF8.GetBytes(xml), "application/xml", "CFDI (XML)")]))
            : document.Content;

        return File(content, document.ContentType, document.FileName);
    }

    /// <summary>
    /// Se resuelve aquí (no en el constructor) para que las plantillas incluidas
    /// o enviadas en la petición funcionen aunque no haya base de datos.
    /// </summary>
    private async Task<TemplateDefinition> StoredTemplateAsync(
        Guid templateId,
        int? version,
        CancellationToken cancellationToken)
    {
        var documents = HttpContext.RequestServices.GetRequiredService<IDocumentService>();

        return (await documents.GetStoredTemplateAsync(templateId, version, cancellationToken)).Definition;
    }

    private async Task<string> ReadBodyAsync(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);

        return await reader.ReadToEndAsync(cancellationToken);
    }
}
