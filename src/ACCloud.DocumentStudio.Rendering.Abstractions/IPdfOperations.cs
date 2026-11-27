namespace ACCloud.DocumentStudio.Rendering.Abstractions;

/// <summary>Operaciones sobre PDFs ya generados: unir, marca de agua y contraseña.</summary>
public interface IPdfOperations
{
    /// <summary>
    /// Une los PDFs en el orden recibido y aplica la marca de agua y la
    /// protección indicadas. Lanza <see cref="DocumentValidationException"/>
    /// si algún PDF no se puede leer.
    /// </summary>
    byte[] Process(IReadOnlyList<byte[]> documents, PdfProcessingOptions options);
}

public sealed record PdfProcessingOptions(
    PdfWatermark? Watermark = null,
    PdfProtection? Protection = null)
{
    public bool IsEmpty => Watermark is null && Protection is null;
}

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
