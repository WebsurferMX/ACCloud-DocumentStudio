using System.Text.Json;
using ACCloud.DocumentStudio.Contracts.Templates;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using ACCloud.DocumentStudio.TemplateEngine.Services;

namespace ACCloud.DocumentStudio.Api.Services;

/// <summary>
/// Plantillas incluidas con la API (carpeta Templates/*.json), cargadas al iniciar.
/// Sus datos de prueba, si los hay, están en Templates/SampleData/{nombre}.json.
/// </summary>
public sealed class BuiltInTemplateProvider
{
    private readonly Dictionary<string, TemplateDefinition> _templates;
    private readonly Dictionary<string, JsonElement> _samples;

    public BuiltInTemplateProvider()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Templates");
        var samples = Path.Combine(folder, "SampleData");

        // Solo el primer nivel: SampleData no contiene plantillas.
        _templates = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json").ToDictionary(
                file => Path.GetFileNameWithoutExtension(file),
                file => TemplateJson.Deserialize(File.ReadAllText(file)),
                StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, TemplateDefinition>(StringComparer.OrdinalIgnoreCase);

        _samples = Directory.Exists(samples)
            ? Directory.EnumerateFiles(samples, "*.json").ToDictionary(
                file => Path.GetFileNameWithoutExtension(file),
                file =>
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(file));
                    return document.RootElement.Clone();
                },
                StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<string> Names => _templates.Keys;

    /// <summary>Galería: datos de Templates/Catalog/catalog.json más el tipo y tamaño de cada plantilla.</summary>
    public IReadOnlyList<BuiltInTemplateInfo> Catalog => _catalog ??= BuildCatalog();

    private IReadOnlyList<BuiltInTemplateInfo>? _catalog;

    private IReadOnlyList<BuiltInTemplateInfo> BuildCatalog()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Templates", "Catalog", "catalog.json");
        var entries = File.Exists(file)
            ? JsonSerializer.Deserialize<Dictionary<string, CatalogEntry>>(File.ReadAllText(file), TemplateJson.Options)
              ?? new Dictionary<string, CatalogEntry>()
            : new Dictionary<string, CatalogEntry>();
        var lookup = new Dictionary<string, CatalogEntry>(entries, StringComparer.OrdinalIgnoreCase);
        var order = entries.Keys.ToList();

        return _templates
            .Select(pair =>
            {
                lookup.TryGetValue(pair.Key, out var entry);
                var (width, height) = PageSizes.Resolve(pair.Value.Page);
                var image = pair.Value.IsImage;

                return new BuiltInTemplateInfo
                {
                    Name = pair.Key,
                    Label = entry?.Label ?? pair.Key,
                    Category = entry?.Category ?? (image ? "Imagen" : "Otros"),
                    Description = entry?.Description,
                    Kind = image ? TemplateDefinition.ImageKind : TemplateDefinition.DocumentKind,
                    WidthMm = width,
                    HeightMm = height,
                    WidthPx = image ? (int)Math.Round(width / 25.4f * TemplateDefinition.ImageDpi) : null,
                    HeightPx = image ? (int)Math.Round(height / 25.4f * TemplateDefinition.ImageDpi) : null
                };
            })
            // Primero las del catálogo, en su orden; después las demás por nombre.
            .OrderBy(info => order.FindIndex(name => string.Equals(name, info.Name, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? i : int.MaxValue)
            .ThenBy(info => info.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private sealed record CatalogEntry(string? Label, string? Category, string? Description);

    public TemplateDefinition Get(string name)
    {
        return _templates.TryGetValue(name, out var template)
            ? template
            : throw new DocumentValidationException(
                $"La plantilla '{name}' no existe. Disponibles: {string.Join(", ", _templates.Keys)}.");
    }

    /// <summary>Datos de prueba de la plantilla incluida; null si no tiene.</summary>
    public JsonElement? GetSampleData(string name)
    {
        return _samples.TryGetValue(name, out var sample) ? sample : null;
    }
}
