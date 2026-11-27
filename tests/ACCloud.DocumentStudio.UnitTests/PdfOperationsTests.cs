using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace ACCloud.DocumentStudio.UnitTests;

public class PdfOperationsTests
{
    private readonly QuestPdfOperations _operations = new();

    static PdfOperationsTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <summary>PDF de prueba con una página por texto.</summary>
    internal static byte[] Pdf(params string[] pages) => Document.Create(container =>
    {
        foreach (var text in pages)
        {
            container.Page(page => page.Content().Text(text));
        }
    }).GeneratePdf();

    private static string[] PageTexts(byte[] pdf, string? password = null)
    {
        using var document = password is null
            ? PdfDocument.Open(pdf)
            : PdfDocument.Open(pdf, new ParsingOptions { Password = password });

        return document.GetPages().Select(p => p.Text).ToArray();
    }

    [Fact]
    public void Merge_Keeps_Order_And_All_Pages()
    {
        var merged = _operations.Process([Pdf("uno", "dos"), Pdf("tres")], new PdfProcessingOptions());

        var texts = PageTexts(merged);

        Assert.Equal(3, texts.Length);
        Assert.Contains("uno", texts[0]);
        Assert.Contains("dos", texts[1]);
        Assert.Contains("tres", texts[2]);
    }

    [Fact]
    public void Single_Document_Without_Options_Is_Returned_As_Is()
    {
        var pdf = Pdf("uno");

        Assert.Same(pdf, _operations.Process([pdf], new PdfProcessingOptions()));
    }

    [Fact]
    public void Watermark_Is_Drawn_On_Every_Page()
    {
        var watermark = new PdfWatermark("CONFIDENCIAL", 60, "#FF0000", 0.2f, -45);

        var result = _operations.Process([Pdf("uno", "dos", "tres")], new PdfProcessingOptions(Watermark: watermark));

        var texts = PageTexts(result);

        Assert.Equal(3, texts.Length);
        Assert.All(texts, text => Assert.Contains("CONFIDENCIAL", text));
        Assert.Contains("dos", texts[1]);
    }

    [Fact]
    public void Password_Is_Required_To_Open()
    {
        var protection = new PdfProtection("secreta", "duenio-123", AllowPrinting: true, AllowCopy: false, AllowModification: false);

        var result = _operations.Process([Pdf("uno")], new PdfProcessingOptions(Protection: protection));

        Assert.ThrowsAny<PdfDocumentEncryptedException>(() => PageTexts(result));
        Assert.Contains("uno", Assert.Single(PageTexts(result, "secreta")));
    }

    [Fact]
    public void Merge_Watermark_And_Password_Together()
    {
        var options = new PdfProcessingOptions(
            new PdfWatermark("BORRADOR", 40, "#808080", 0.15f, 0),
            new PdfProtection("abc", "xyz", true, false, false));

        var result = _operations.Process([Pdf("uno"), Pdf("dos")], options);

        var texts = PageTexts(result, "abc");

        Assert.Equal(2, texts.Length);
        Assert.All(texts, text => Assert.Contains("BORRADOR", text));
    }

    [Fact]
    public void Invalid_Pdf_Is_A_Validation_Error()
    {
        Assert.Throws<DocumentValidationException>(() =>
            _operations.Process([Pdf("uno"), "no es pdf"u8.ToArray()], new PdfProcessingOptions()));
    }

    [Fact]
    public void Damaged_Pdf_Is_A_Validation_Error()
    {
        var damaged = "%PDF-1.7\n basura sin estructura"u8.ToArray();

        Assert.Throws<DocumentValidationException>(() =>
            _operations.Process([Pdf("uno"), damaged], new PdfProcessingOptions()));
    }

    [Theory]
    [InlineData("#808080", 0.15f, "#26808080")]
    [InlineData("#ff0000", 1f, "#FFFF0000")]
    [InlineData("#000000", 0f, "#00000000")]
    public void Opacity_Is_Encoded_As_Alpha(string color, float opacity, string expected)
    {
        Assert.Equal(expected, QuestPdfOperations.WithOpacity(color, opacity));
    }
}
