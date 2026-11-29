using System.Globalization;
using System.Text;

namespace ACCloud.DocumentStudio.Infrastructure.Import;

/// <summary>
/// Nombres de campo únicos a partir de las primeras palabras de un texto importado:
/// "¡Gran venta de invierno!" → gran_venta_de.
/// </summary>
internal sealed class ImportFieldNames
{
    private readonly HashSet<string> _used = [];

    public string For(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var words = new List<string>();
        var current = new StringBuilder();

        foreach (var c in normalized)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                current.Append(char.ToLowerInvariant(c));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }

            if (words.Count == 3)
            {
                break;
            }
        }

        if (current.Length > 0 && words.Count < 3)
        {
            words.Add(current.ToString());
        }

        var name = string.Join('_', words);
        if (name.Length == 0 || char.IsDigit(name[0]))
        {
            name = "texto" + (name.Length > 0 ? "_" + name : string.Empty);
        }

        name = name[..Math.Min(name.Length, 40)].TrimEnd('_');
        var unique = name;
        for (var i = 2; !_used.Add(unique); i++)
        {
            unique = $"{name}_{i}";
        }

        return unique;
    }
}
