namespace ACCloud.DocumentStudio.Rendering.Abstractions;

/// <summary>Operaciones sobre PDFs ya generados: unir, fondo, marca de agua, adjuntos y contraseña.</summary>
public interface IPdfOperations
{
    /// <summary>
    /// Une los PDFs en el orden recibido y aplica, en este orden, el fondo, la
    /// marca de agua, los adjuntos y la
    /// protección. Lanza <see cref="DocumentValidationException"/>
    /// si algún PDF no se puede leer.
    /// </summary>
    byte[] Process(IReadOnlyList<byte[]> documents, PdfProcessingOptions options);
}

public sealed record PdfProcessingOptions(
    PdfWatermark? Watermark = null,
    PdfProtection? Protection = null,
    IReadOnlyList<PdfAttachment>? Attachments = null,
    byte[]? Background = null)
{
    public bool IsEmpty => Watermark is null && Protection is null && Attachments is not { Count: > 0 } && Background is null;
}

/// <summary>Archivo incrustado en el PDF (p. ej. el XML del CFDI). Los visores lo muestran como adjunto.</summary>
public sealed record PdfAttachment(string FileName, byte[] Content, string MimeType, string? Description = null);

/// <summary>Texto que se dibuja al centro de cada página, encima del contenido.</summary>
public sealed record PdfWatermark(
    string Text,
    float FontSize,
    string Color,
    float Opacity,
    float Rotation);

/// <summary>Cifrado AES-256. Sin la contraseña de usuario el PDF no se abre.</summary>
public sealed record PdfProtection(
    string UserPassword,
    string OwnerPassword,
    bool AllowPrinting,
    bool AllowCopy,
    bool AllowModification);
