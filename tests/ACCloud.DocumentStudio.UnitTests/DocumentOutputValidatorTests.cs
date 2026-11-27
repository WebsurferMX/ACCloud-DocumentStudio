using ACCloud.DocumentStudio.Application.Documents;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Rendering.Abstractions;

namespace ACCloud.DocumentStudio.UnitTests;

public class DocumentOutputValidatorTests
{
    private static CreateDocumentRequest Request(Action<CreateDocumentRequest> configure)
    {
        var request = new CreateDocumentRequest { TemplateId = Guid.NewGuid() };
        configure(request);
        return request;
    }

    [Theory]
    [InlineData("file", false)]
    [InlineData("URL", true)]
    [InlineData(" url ", true)]
    public void Output_Is_Parsed(string output, bool expectedUrl)
    {
        Assert.Equal(expectedUrl, DocumentOutputValidator.ValidateDelivery(Request(r => r.Output = output), 100, false));
    }

    [Theory]
    [InlineData("ftp")]
    [InlineData("")]
    public void Unknown_Output_Is_Rejected(string output)
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.ValidateDelivery(Request(r => r.Output = output), 100, false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Expiration_Out_Of_Range_Is_Rejected(int minutes)
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.ValidateDelivery(Request(r => r.Expiration = minutes), 100, false));
    }

    [Fact]
    public void Webhook_Only_In_Async()
    {
        var request = Request(r => r.WebhookUrl = "https://example.com/hook");

        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.ValidateDelivery(request, 100, isAsync: false));
        DocumentOutputValidator.ValidateDelivery(request, 100, isAsync: true);
    }

    [Theory]
    [InlineData("ftp://example.com/hook")]
    [InlineData("/relativa")]
    [InlineData("https://user:pass@example.com/hook")]
    public void Invalid_Webhook_Url_Is_Rejected(string url)
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.ValidateDelivery(Request(r => r.WebhookUrl = url), 100, isAsync: true));
    }

    [Fact]
    public void Password_Generates_Random_Owner_Password()
    {
        var options = DocumentOutputValidator.BuildPdfOptions(Request(r => r.Password = "abc"), "pdf");

        Assert.NotNull(options.Protection);
        Assert.Equal("abc", options.Protection!.UserPassword);
        Assert.NotEqual("abc", options.Protection.OwnerPassword);
        Assert.True(options.Protection.OwnerPassword.Length >= 24);
        Assert.True(options.Protection.AllowPrinting);
        Assert.False(options.Protection.AllowCopy);
    }

    [Fact]
    public void Same_Owner_And_User_Password_Is_Rejected()
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.BuildPdfOptions(Request(r => { r.Password = "abc"; r.OwnerPassword = "abc"; }), "pdf"));
    }

    [Fact]
    public void Owner_Password_Without_Password_Is_Rejected()
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.BuildPdfOptions(Request(r => r.OwnerPassword = "abc"), "pdf"));
    }

    [Fact]
    public void Password_And_Watermark_Only_For_Pdf()
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.BuildPdfOptions(Request(r => r.Password = "abc"), "png"));
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.BuildPdfOptions(Request(r => r.Watermark = new WatermarkRequest { Text = "X" }), "png"));
    }

    [Fact]
    public void Watermark_Defaults()
    {
        var options = DocumentOutputValidator.BuildPdfOptions(Request(r => r.Watermark = new WatermarkRequest { Text = " COPIA " }), "pdf");

        Assert.Equal(new PdfWatermark("COPIA", 60, "#808080", 0.15f, -45), options.Watermark);
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData("X", "rojo", null)]
    [InlineData("X", null, 1.5f)]
    public void Invalid_Watermark_Is_Rejected(string text, string? color, float? opacity)
    {
        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.BuildPdfOptions(
            Request(r => r.Watermark = new WatermarkRequest { Text = text, Color = color, Opacity = opacity }), "pdf"));
    }

    [Fact]
    public void Merge_Items_Need_Exactly_One_Source()
    {
        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.ParseMergeItems([]));
        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.ParseMergeItems([new MergeDocumentItem()]));
        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.ParseMergeItems(
            [new MergeDocumentItem { TemplateId = Guid.NewGuid(), Pdf = "JVBERi0=" }]));
        Assert.Throws<DocumentValidationException>(() => DocumentOutputValidator.ParseMergeItems(
            Enumerable.Range(0, DocumentOutputValidator.MaxMergeItems + 1).Select(_ => new MergeDocumentItem { TemplateId = Guid.NewGuid() }).ToList()));
    }

    [Fact]
    public void Merge_Pdf_Is_Decoded_With_Or_Without_Data_Uri()
    {
        var pdf = PdfOperationsTests.Pdf("uno");
        var base64 = Convert.ToBase64String(pdf);

        var parsed = DocumentOutputValidator.ParseMergeItems(
        [
            new MergeDocumentItem { Pdf = base64 },
            new MergeDocumentItem { Pdf = "data:application/pdf;base64," + base64 },
            new MergeDocumentItem { TemplateId = Guid.NewGuid() }
        ]);

        Assert.Equal(pdf, parsed[0]);
        Assert.Equal(pdf, parsed[1]);
        Assert.Null(parsed[2]);
    }

    [Theory]
    [InlineData("esto no es base64!")]
    [InlineData("aG9sYSBtdW5kbw==")] // "hola mundo": base64 válido, pero no PDF
    public void Merge_Invalid_Pdf_Is_Rejected(string value)
    {
        Assert.Throws<DocumentValidationException>(() =>
            DocumentOutputValidator.ParseMergeItems([new MergeDocumentItem { Pdf = value }]));
    }
}
