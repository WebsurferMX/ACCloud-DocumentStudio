using System.Text.Json;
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
