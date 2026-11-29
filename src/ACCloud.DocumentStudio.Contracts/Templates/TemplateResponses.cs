using System.Text.Json;
using ACCloud.DocumentStudio.TemplateEngine.Models;

namespace ACCloud.DocumentStudio.Contracts.Templates;

public class TemplateSummaryResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    /// <summary>Draft | Published | Archived</summary>
    public string Status { get; init; } = string.Empty;

    public int CurrentVersion { get; init; }

    public int? PublishedVersion { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

/// <summary>Plantilla con la definición de su versión más reciente.</summary>
public sealed class TemplateDetailResponse : TemplateSummaryResponse
{
    public TemplateDefinition Definition { get; init; } = new();

    public JsonElement? SampleData { get; init; }
}

public class TemplateVersionSummaryResponse
{
    public int Version { get; init; }

    public string? Comment { get; init; }

    public DateTime CreatedAt { get; init; }

    public bool IsCurrent { get; init; }

    public bool IsPublished { get; init; }
}

public sealed class TemplateVersionResponse : TemplateVersionSummaryResponse
{
    public Guid TemplateId { get; init; }

    public TemplateDefinition Definition { get; init; } = new();

    public JsonElement? SampleData { get; init; }
}

public sealed class PagedResponse<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int Total { get; init; }
}

/// <summary>Plantilla de la galería incluida con la API.</summary>
public sealed class BuiltInTemplateInfo
{
    /// <summary>Nombre para <c>from-builtin</c> y <c>templateName</c>, p. ej. <c>cfdi-factura</c>.</summary>
    public string Name { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    /// <summary>CFDI, Imagen u Otros.</summary>
    public string Category { get; init; } = string.Empty;

    public string? Description { get; init; }

    /// <summary>document | image</summary>
    public string Kind { get; init; } = "document";

    /// <summary>Tamaño de página en mm.</summary>
    public float WidthMm { get; init; }

    public float HeightMm { get; init; }

    /// <summary>Solo plantillas de imagen: tamaño de salida en píxeles.</summary>
    public int? WidthPx { get; init; }

    public int? HeightPx { get; init; }
}

/// <summary>Resultado de importar un diseño (PowerPoint o Canva).</summary>
public sealed class ImportedTemplateResponse
{
    public TemplateDetailResponse Template { get; init; } = new();

    /// <summary>Lo que no se pudo convertir tal cual (rotación, recortes, degradados…).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public int SlideCount { get; init; }
}
