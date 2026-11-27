using ACCloud.DocumentStudio.Rendering.Abstractions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ACCloud.DocumentStudio.Renderer.Services;

/// <summary>
/// Implementa <see cref="IPdfOperations"/> con <c>DocumentOperation</c> de QuestPDF
/// (qpdf nativo). Esa API trabaja con rutas de archivo, así que cada llamada usa
/// una carpeta temporal propia que se borra al terminar.
/// </summary>
public sealed class QuestPdfOperations : IPdfOperations
{
    /// <summary>
    /// La marca de agua se dibuja en una página cuadrada. qpdf reduce la página
    /// de overlay hasta que cabe en la de destino y la centra, así que el texto
    /// queda al centro en cualquier tamaño y orientación.
    /// </summary>
    private const float WatermarkPageSize = 612f;

    public byte[] Process(IReadOnlyList<byte[]> documents, PdfProcessingOptions options)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(options);

        if (documents.Count == 0)
        {
            throw new DocumentValidationException("No hay documentos que procesar.");
        }

        if (documents.Count == 1 && options.IsEmpty)
        {
            return documents[0];
        }

        var directory = Path.Combine(Path.GetTempPath(), "documentstudio", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var inputs = new List<string>(documents.Count);

            for (var i = 0; i < documents.Count; i++)
            {
                if (!LooksLikePdf(documents[i]))
                {
                    throw new DocumentValidationException($"El documento {i + 1} no es un PDF.");
                }

                var path = Path.Combine(directory, $"input-{i}.pdf");
                File.WriteAllBytes(path, documents[i]);
                inputs.Add(path);
            }

            var operation = DocumentOperation.LoadFile(inputs[0]);

            foreach (var path in inputs.Skip(1))
            {
                operation = operation.MergeFile(path);
            }

            if (options.Background is { } background)
            {
                if (!LooksLikePdf(background))
                {
                    throw new DocumentValidationException("El fondo (backgroundPdf) no es un PDF.");
                }

                var backgroundPath = Path.Combine(directory, "background.pdf");
                File.WriteAllBytes(backgroundPath, background);

                // Las páginas del fondo van en orden; si el documento tiene más, se repite la última.
                operation = operation.UnderlayFile(new DocumentOperation.LayerConfiguration
                {
                    FilePath = backgroundPath,
                    RepeatSourcePages = "z"
                });
            }

            if (options.Watermark is { } watermark)
            {
                var watermarkPath = Path.Combine(directory, "watermark.pdf");
                File.WriteAllBytes(watermarkPath, BuildWatermark(watermark));

                operation = operation.OverlayFile(new DocumentOperation.LayerConfiguration
                {
                    FilePath = watermarkPath,
                    RepeatSourcePages = "1"
                });
            }

            foreach (var (attachment, index) in (options.Attachments ?? []).Select((a, i) => (a, i)))
            {
                // El nombre del adjunto dentro del PDF es el del archivo, así que se escribe con su nombre real.
                var attachmentDirectory = Directory.CreateDirectory(Path.Combine(directory, $"attachment-{index}")).FullName;
                var attachmentPath = Path.Combine(attachmentDirectory, SafeAttachmentName(attachment.FileName));
                File.WriteAllBytes(attachmentPath, attachment.Content);

                operation = operation.AddAttachment(new DocumentOperation.DocumentAttachment
                {
                    FilePath = attachmentPath,
                    AttachmentName = attachment.FileName,
                    MimeType = attachment.MimeType,
                    Description = attachment.Description,
                    // Otra representación del mismo documento (como el XML de Factur-X).
                    Relationship = DocumentOperation.DocumentAttachmentRelationship.Alternative
                });
            }

            if (options.Protection is { } protection)
            {
                operation = operation.Encrypt(new DocumentOperation.Encryption256Bit
                {
                    UserPassword = protection.UserPassword,
                    OwnerPassword = protection.OwnerPassword,
                    AllowPrinting = protection.AllowPrinting,
                    AllowContentExtraction = protection.AllowCopy,
                    AllowModification = protection.AllowModification,
                    AllowAnnotation = protection.AllowModification,
                    AllowAssembly = protection.AllowModification,
                    AllowFillingForms = protection.AllowModification,
                    EncryptMetadata = true
                });
            }

            var output = Path.Combine(directory, "output.pdf");

            try
            {
                operation.Save(output);
            }
            catch (Exception ex) when (ex is not DocumentValidationException)
            {
                // qpdf rechaza PDFs dañados o cifrados.
                throw new DocumentValidationException(
                    $"No se pudo procesar el PDF: alguno de los documentos está dañado o protegido con contraseña. ({ex.Message})");
            }

            return File.ReadAllBytes(output);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    internal static byte[] BuildWatermark(PdfWatermark watermark)
    {
        var color = WithOpacity(watermark.Color, watermark.Opacity);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(new PageSize(WatermarkPageSize, WatermarkPageSize));
                page.Margin(0);
                page.PageColor(Colors.Transparent);

                page.Content()
                    .AlignCenter()
                    .AlignMiddle()
                    .Rotate(watermark.Rotation)
                    .Text(watermark.Text)
                    .FontSize(watermark.FontSize)
                    .FontColor(color)
                    .Bold();
            });
        }).GeneratePdf();
    }

    /// <summary>"#RRGGBB" + opacidad → "#AARRGGBB", que es lo que entiende QuestPDF.</summary>
    internal static string WithOpacity(string color, float opacity)
    {
        var hex = color.TrimStart('#');
        var alpha = (int)Math.Round(Math.Clamp(opacity, 0f, 1f) * 255);

        return $"#{alpha:X2}{hex.ToUpperInvariant()}";
    }

    /// <summary>Solo el nombre (sin rutas) y sin caracteres no válidos para un archivo.</summary>
    internal static string SafeAttachmentName(string name)
    {
        var clean = string.Concat(Path.GetFileName(name ?? string.Empty).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        return clean.Length == 0 ? "adjunto" : clean;
    }

    private static bool LooksLikePdf(byte[] content)
    {
        // La especificación permite basura antes de "%PDF-" en los primeros 1024 bytes.
        var limit = Math.Min(content.Length, 1024);

        return content.AsSpan(0, limit).IndexOf("%PDF-"u8) >= 0;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // No es crítico: queda en la carpeta temporal del sistema.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
