using System.Text.Json;
using ACCloud.DocumentStudio.Api.Services;
using ACCloud.DocumentStudio.Contracts.Templates;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using Microsoft.AspNetCore.Mvc;

namespace ACCloud.DocumentStudio.Api.Controllers;

/// <summary>Plantillas incluidas con la API (galería).</summary>
[ApiController]
[Route("api/templates/builtin")]
public sealed class BuiltInTemplatesController : ControllerBase
{
    private readonly BuiltInTemplateProvider _templates;

    public BuiltInTemplatesController(BuiltInTemplateProvider templates)
    {
        _templates = templates;
    }

    [HttpGet]
    public IReadOnlyCollection<string> List() => _templates.Names;

    /// <summary>Galería con nombre visible, categoría, descripción, tipo y tamaño de cada plantilla.</summary>
    [HttpGet("catalog")]
    public IReadOnlyList<BuiltInTemplateInfo> Catalog() => _templates.Catalog;

    /// <summary>Datos de prueba de la plantilla incluida (para la vista previa de la galería).</summary>
    [HttpGet("{name}/sample-data")]
    public ActionResult<JsonElement> SampleData(string name)
    {
        _templates.Get(name);
        return _templates.GetSampleData(name) is { } sample ? sample : NoContent();
    }

    [HttpGet("{name}")]
    public TemplateDefinition Get(string name) => _templates.Get(name);
}
