using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Rendering.Abstractions;

namespace ACCloud.DocumentStudio.Application.Documents;

/// <summary>Valida las opciones de entrega y las convierte al modelo de operaciones PDF.</summary>
public static partial class DocumentOutputValidator
{
    public const int MaxMergeItems = 20;
    public const int MaxPasswordLength = 128;
    public const int MaxWatermarkLength = 200;

    /// <summary>Valida output, expiración y webhook. Devuelve true si la salida es por URL.</summary>
    public static bool ValidateDelivery(DocumentOutputOptions options, int maxExpirationMinutes, bool isAsync)
    {
        var output = (options.Output ?? "file").Trim().ToLowerInvariant();

        if (output is not ("file" or "url"))
        {
            throw new DocumentValidationException($"output '{options.Output}' no es válido. Usa file o url.");
        }

        if (options.Expiration is { } minutes && (minutes < 1 || minutes > maxExpirationMinutes))
        {
            throw new DocumentValidationException(
                $"expiration debe estar entre 1 y {maxExpirationMinutes} minutos.");
        }

        if (!string.IsNullOrWhiteSpace(options.WebhookUrl))
        {
            if (!isAsync)
            {
                throw new DocumentValidationException(
                    "webhookUrl solo aplica a las rutas asíncronas (/api/v1/documents/async y /api/v1/documents/merge/async).");
            }

            ValidateWebhookUrl(options.WebhookUrl);
        }

        return output == "url";
    }

    /// <summary>Convierte contraseña y marca de agua. Ambas solo aplican a PDF.</summary>
    public static PdfProcessingOptions BuildPdfOptions(DocumentOutputOptions options, string? format)
    {
        var isPdf = string.Equals((format ?? "pdf").Trim(), "pdf", StringComparison.OrdinalIgnoreCase);
        var protection = BuildProtection(options);
        var watermark = BuildWatermark(options.Watermark);

        if (!isPdf && (protection is not null || watermark is not null))
        {
            throw new DocumentValidationException("password y watermark solo aplican al formato pdf.");
        }

        return new PdfProcessingOptions(watermark, protection);
    }

    /// <summary>Revisa cada elemento y decodifica los PDFs en base64 (null en los de plantilla).</summary>
    public static IReadOnlyList<byte[]?> ParseMergeItems(IReadOnlyList<MergeDocumentItem>? items)
    {
        if (items is null || items.Count == 0)
        {
            throw new DocumentValidationException("items debe tener al menos un documento.");
        }

        if (items.Count > MaxMergeItems)
        {
            throw new DocumentValidationException($"items admite como máximo {MaxMergeItems} documentos.");
        }

        var result = new byte[]?[items.Count];

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i] ?? throw new DocumentValidationException($"items[{i}] está vacío.");
            var hasTemplate = item.TemplateId is { } id && id != Guid.Empty;
            var hasPdf = !string.IsNullOrWhiteSpace(item.Pdf);

            if (hasTemplate == hasPdf)
            {
                throw new DocumentValidationException($"items[{i}] debe tener templateId o pdf (solo uno).");
            }

            if (hasPdf)
            {
                if (item.Version is not null || item.Data is { ValueKind: not (System.Text.Json.JsonValueKind.Undefined or System.Text.Json.JsonValueKind.Null) })
                {
                    throw new DocumentValidationException($"items[{i}]: version y data solo aplican con templateId.");
                }

                result[i] = DecodePdf(item.Pdf!, i);
            }
        }

        return result;
    }

    private static PdfProtection? BuildProtection(DocumentOutputOptions options)
    {
        if (options.Password is null)
        {
            if (options.OwnerPassword is not null || options.Permissions is not null)
            {
                throw new DocumentValidationException("ownerPassword y permissions requieren password.");
            }

            return null;
        }

        ValidatePassword(options.Password, "password");

        var owner = options.OwnerPassword;

        if (owner is null)
        {
            owner = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        }
        else
        {
            ValidatePassword(owner, "ownerPassword");

            if (owner == options.Password)
            {
                throw new DocumentValidationException("ownerPassword debe ser distinta de password.");
            }
        }

        var permissions = options.Permissions ?? new PdfPermissionsRequest();

        return new PdfProtection(options.Password, owner, permissions.Print, permissions.Copy, permissions.Modify);
    }

    private static void ValidatePassword(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DocumentValidationException($"{field} no puede estar vacía.");
        }

        if (value.Length > MaxPasswordLength)
        {
            throw new DocumentValidationException($"{field} no puede tener más de {MaxPasswordLength} caracteres.");
        }
    }

    private static PdfWatermark? BuildWatermark(WatermarkRequest? request)
    {
        if (request is null)
        {
            return null;
        }

        var text = request.Text?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            throw new DocumentValidationException("watermark.text es obligatorio.");
        }

        if (text.Length > MaxWatermarkLength)
        {
            throw new DocumentValidationException($"watermark.text no puede tener más de {MaxWatermarkLength} caracteres.");
        }

        var fontSize = request.FontSize ?? 60;
        var opacity = request.Opacity ?? 0.15f;
        var rotation = request.Rotation ?? -45;
        var color = request.Color ?? "#808080";

        if (fontSize is < 6 or > 300)
        {
            throw new DocumentValidationException("watermark.fontSize debe estar entre 6 y 300.");
        }

        if (opacity is < 0 or > 1)
        {
            throw new DocumentValidationException("watermark.opacity debe estar entre 0 y 1.");
        }

        if (rotation is < -360 or > 360)
        {
            throw new DocumentValidationException("watermark.rotation debe estar entre -360 y 360.");
        }

        if (!HexColor().IsMatch(color))
        {
            throw new DocumentValidationException("watermark.color debe tener el formato #RRGGBB.");
        }

        return new PdfWatermark(text, fontSize, color, opacity, rotation);
    }

    private static void ValidateWebhookUrl(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new DocumentValidationException("webhookUrl debe ser una URL absoluta http o https.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new DocumentValidationException("webhookUrl no puede llevar usuario ni contraseña.");
        }
    }

    private static byte[] DecodePdf(string value, int index)
    {
        var text = value.Trim();
        var comma = text.IndexOf(',');

        // Acepta también "data:application/pdf;base64,...".
        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
        {
            text = text[(comma + 1)..];
        }

        var buffer = new byte[text.Length * 3 / 4 + 3];

        if (!Convert.TryFromBase64String(text, buffer, out var written))
        {
            throw new DocumentValidationException($"items[{index}].pdf no es base64 válido.");
        }

        if (written < 5 || !buffer.AsSpan(0, Math.Min(written, 1024)).ContainsPdfHeader())
        {
            throw new DocumentValidationException($"items[{index}].pdf no es un PDF.");
        }

        return buffer[..written];
    }

    private static bool ContainsPdfHeader(this Span<byte> span) => span.IndexOf("%PDF-"u8) >= 0;

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}
