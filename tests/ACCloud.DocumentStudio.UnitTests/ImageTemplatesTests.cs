using System.Buffers.Binary;
using System.Text.Json;
using ACCloud.DocumentStudio.Application.Templates;
using ACCloud.DocumentStudio.Infrastructure.Import;
using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.Rendering.Abstractions.Models;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using ACCloud.DocumentStudio.TemplateEngine.Services;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using QuestPDF.Infrastructure;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace ACCloud.DocumentStudio.UnitTests;

/// <summary>Plantillas de imagen (galería) e importación de diseños de PowerPoint/Canva.</summary>
public class ImageTemplatesTests
{
    static ImageTemplatesTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static readonly TemplateCompiler Compiler = new(new TemplateResolver());

    private static string TestData(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    private static JsonElement SampleData(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Templates", "SampleData", $"{name}.json"))).RootElement;

    private static async Task<IReadOnlyList<byte[]>> RenderPngAsync(TemplateDefinition template, JsonElement data) =>
        await new QuestPdfRenderer(new HttpImageLoader(new HttpClient()))
            .RenderPreviewAsync(Compiler.Compile(template, data), TemplateDefinition.ImageDpi);

    private static (int Width, int Height) PngSize(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));

    // ---------------- Galería de imagen ----------------

    [Theory]
    [InlineData("img-post-promocion", 1080, 1080)]
    [InlineData("img-historia-anuncio", 1080, 1920)]
    [InlineData("img-banner-evento", 1600, 900)]
    [InlineData("img-certificado", 2000, 1414)]
    [InlineData("img-cupon-regalo", 1200, 600)]
    public async Task Gallery_Image_Template_Renders_One_Png_At_Exact_Size(string name, int width, int height)
    {
        var template = TemplateJson.Deserialize(TestData($"{name}.json"));
        var data = SampleData(name);

        Assert.True(template.IsImage);
        Assert.Equal("png", template.DefaultFormat());

        var compiled = Compiler.Compile(template, data);
        var texts = compiled.Body.SelectMany(b => b.Elements).OfType<RenderTextElement>().ToList();
        Assert.NotEmpty(texts);
        Assert.DoesNotContain(texts, t => t.Text.Contains("{{"));

        var pages = await RenderPngAsync(template, data);

        Assert.Single(pages);
        Assert.Equal((width, height), PngSize(pages[0]));
    }

    [Fact]
    public void Document_Templates_Keep_Pdf_As_Default_Format()
    {
        var template = TemplateJson.Deserialize(TestData("cfdi-factura.json"));

        Assert.False(template.IsImage);
        Assert.Equal("pdf", template.DefaultFormat());
        Assert.Equal(285.75f, TemplateDefinition.PixelsToMm(1080), 3);
    }

    [Theory]
    [InlineData("Arial")]
    [InlineData("Times New Roman")]
    [InlineData("Courier New")]
    public async Task Editor_Font_Options_Render(string font)
    {
        var template = new TemplateDefinition
        {
            Sections =
            [
                new SectionDefinition
                {
                    Height = 20,
                    Elements = [new TextElementDefinition { X = 0, Y = 0, Width = 100, Height = 10, Value = "Fuente", FontFamily = font }]
                }
            ]
        };

        var pages = await RenderPngAsync(template, JsonSerializer.SerializeToElement(new { }));

        Assert.Single(pages);
    }

    // ---------------- Importación de PowerPoint ----------------

    private static readonly PptxTemplateImporter Importer = new();

    /// <summary>PNG de 1×1 píxel.</summary>
    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>Presentación de una diapositiva de 1080×1080 px, como la que descarga Canva.</summary>
    internal static MemoryStream BuildPptx(int slides = 1)
    {
        var stream = new MemoryStream();
        using (var document = PresentationDocument.Create(stream, PresentationDocumentType.Presentation))
        {
            var presentationPart = document.AddPresentationPart();
            var slideIds = new P.SlideIdList();

            for (var i = 0; i < slides; i++)
            {
                var slidePart = presentationPart.AddNewPart<SlidePart>($"rIdSlide{i}");
                var image = slidePart.AddImagePart(ImagePartType.Png, "rIdImg");
                using (var png = new MemoryStream(Pixel))
                {
                    image.FeedData(png);
                }

                slidePart.Slide = BuildSlide();
                slideIds.Append(new P.SlideId { Id = (uint)(256 + i), RelationshipId = $"rIdSlide{i}" });
            }

            presentationPart.Presentation = new P.Presentation(
                slideIds,
                new P.SlideSize { Cx = 1080 * 9525, Cy = 1080 * 9525 },
                new P.NotesSize { Cx = 6858000, Cy = 9144000 });
        }

        stream.Position = 0;
        return stream;
    }

    private static A.Transform2D Xfrm(long x, long y, long cx, long cy, int rotation = 0)
    {
        var xfrm = new A.Transform2D(new A.Offset { X = x, Y = y }, new A.Extents { Cx = cx, Cy = cy });
        if (rotation != 0)
        {
            xfrm.Rotation = rotation;
        }

        return xfrm;
    }

    private static P.Slide BuildSlide()
    {
        const long mm = 36000;
        var tree = new P.ShapeTree(
            new P.NonVisualGroupShapeProperties(
                new P.NonVisualDrawingProperties { Id = 1, Name = "" },
                new P.NonVisualGroupShapeDrawingProperties(),
                new P.ApplicationNonVisualDrawingProperties()),
            new P.GroupShapeProperties(),

            // Elipse azul de 50 mm.
            new P.Shape(
                new P.NonVisualShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 2, Name = "Círculo" },
                    new P.NonVisualShapeDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.ShapeProperties(
                    Xfrm(10 * mm, 20 * mm, 50 * mm, 50 * mm),
                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Ellipse },
                    new A.SolidFill(new A.RgbColorModelHex { Val = "1E40AF" }))),

            // Texto centrado, negritas, 40 pt, color blanco, fuente de Canva, con salto de línea.
            new P.Shape(
                new P.NonVisualShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 3, Name = "Título" },
                    new P.NonVisualShapeDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.ShapeProperties(
                    Xfrm(20 * mm, 100 * mm, 200 * mm, 40 * mm, rotation: 900000),
                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
                    new A.NoFill()),
                new P.TextBody(
                    new A.BodyProperties { Anchor = A.TextAnchoringTypeValues.Center, LeftInset = 0, RightInset = 0, TopInset = 0, BottomInset = 0 },
                    new A.ListStyle(),
                    new A.Paragraph(
                        new A.ParagraphProperties { Alignment = A.TextAlignmentTypeValues.Center },
                        new A.Run(
                            new A.RunProperties(
                                new A.SolidFill(new A.RgbColorModelHex { Val = "FFFFFF" }),
                                new A.LatinFont { Typeface = "Canva Sans" }) { FontSize = 4000, Bold = true },
                            new A.Text("¡Gran venta"))),
                    new A.Paragraph(
                        new A.Run(new A.RunProperties { FontSize = 4000, Bold = true }, new A.Text("de invierno!"))))),

            // Imagen de 30×30 mm.
            new P.Picture(
                new P.NonVisualPictureProperties(
                    new P.NonVisualDrawingProperties { Id = 4, Name = "Foto" },
                    new P.NonVisualPictureDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.BlipFill(new A.Blip { Embed = "rIdImg" }, new A.Stretch(new A.FillRectangle())),
                new P.ShapeProperties(Xfrm(150 * mm, 10 * mm, 30 * mm, 30 * mm))),

            // Grupo escalado al doble y desplazado: su hijo de 10×10 mm en (0,0) queda de 20×20 mm en (100,200).
            new P.GroupShape(
                new P.NonVisualGroupShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 5, Name = "Grupo" },
                    new P.NonVisualGroupShapeDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.GroupShapeProperties(new A.TransformGroup(
                    new A.Offset { X = 100 * mm, Y = 200 * mm },
                    new A.Extents { Cx = 20 * mm, Cy = 20 * mm },
                    new A.ChildOffset { X = 0, Y = 0 },
                    new A.ChildExtents { Cx = 10 * mm, Cy = 10 * mm })),
                new P.Shape(
                    new P.NonVisualShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 6, Name = "Cuadro" },
                        new P.NonVisualShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.ShapeProperties(
                        Xfrm(0, 0, 10 * mm, 10 * mm),
                        new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
                        new A.SolidFill(new A.RgbColorModelHex { Val = "F59E0B" })))));

        var background = new P.Background(new P.BackgroundProperties(
            new A.SolidFill(new A.RgbColorModelHex { Val = "0F172A" }),
            new A.EffectList()));

        return new P.Slide(new P.CommonSlideData(background, tree));
    }

    [Fact]
    public void Pptx_Slide_Becomes_Image_Template_With_Shapes_Text_Image_And_Background()
    {
        using var pptx = BuildPptx();
        var result = Importer.Import(pptx, new PptxImportOptions());
        var definition = result.Definition;
        var elements = definition.Sections.Single().Elements;

        Assert.True(definition.IsImage);
        Assert.Equal(285.75f, definition.Page.Width, 2);
        Assert.Equal(285.75f, definition.Page.Height, 2);
        Assert.Equal(0, definition.Page.Margin.Top);
        Assert.Equal(1, result.SlideCount);

        var background = Assert.IsType<RectElementDefinition>(elements[0]);
        Assert.Equal("#0F172A", background.FillColor);
        Assert.Equal(definition.Page.Width, background.Width);

        var circle = elements.OfType<RectElementDefinition>().Single(r => r.FillColor == "#1E40AF");
        Assert.Equal((10f, 20f, 50f, 50f), (circle.X, circle.Y, circle.Width, circle.Height));
        Assert.Equal(25f, circle.CornerRadius);

        var text = elements.OfType<TextElementDefinition>().Single();
        Assert.Equal("{{data.gran_venta_de}}", text.Value);
        Assert.Equal("¡Gran venta\nde invierno!", (string?)result.SampleData["gran_venta_de"]);
        Assert.Equal((40f, true, "#FFFFFF", "center", "middle", "Canva Sans"),
            (text.FontSize, text.Bold, text.Color, text.Align, text.VerticalAlign, text.FontFamily));
        Assert.Equal((20f, 100f, 200f, 40f), (text.X, text.Y, text.Width, text.Height));

        var image = elements.OfType<ImageElementDefinition>().Single();
        Assert.StartsWith("data:image/png;base64,", image.Source);
        Assert.Equal((150f, 10f, 30f, 30f), (image.X, image.Y, image.Width, image.Height));

        var grouped = elements.OfType<RectElementDefinition>().Single(r => r.FillColor == "#F59E0B");
        Assert.Equal((100f, 200f, 20f, 20f), (grouped.X, grouped.Y, grouped.Width, grouped.Height));

        // Orden de dibujo = orden del archivo.
        Assert.Equal(elements.Select((_, i) => i), elements.Select(e => e.ZIndex));
        Assert.Contains(result.Warnings, w => w.Contains("rotación"));
    }

    [Fact]
    public async Task Imported_Template_Renders_Png_With_Unknown_Font_And_Its_Sample_Data()
    {
        using var pptx = BuildPptx();
        var result = Importer.Import(pptx, new PptxImportOptions());

        var pages = await RenderPngAsync(result.Definition, JsonSerializer.SerializeToElement(result.SampleData));

        Assert.Equal((1080, 1080), PngSize(Assert.Single(pages)));
    }

    [Fact]
    public void Texts_Stay_Fixed_When_Not_Bound_And_Document_Kind_Keeps_Exact_Size()
    {
        using var pptx = BuildPptx(slides: 2);
        var result = Importer.Import(pptx, new PptxImportOptions(Slide: 2, Kind: TemplateDefinition.DocumentKind, BindTexts: false));

        Assert.False(result.Definition.IsImage);
        Assert.Equal("¡Gran venta\nde invierno!", result.Definition.Sections.Single().Elements.OfType<TextElementDefinition>().Single().Value);
        Assert.Empty(result.SampleData);
        Assert.Equal(2, result.SlideCount);
        Assert.Contains(result.Warnings, w => w.Contains("2 diapositivas"));
    }

    [Fact]
    public void Invalid_File_And_Missing_Slide_Are_Rejected()
    {
        using var notPptx = new MemoryStream("esto no es un pptx"u8.ToArray());
        Assert.Throws<DocumentValidationException>(() => Importer.Import(notPptx, new PptxImportOptions()));

        using var pptx = BuildPptx();
        var error = Assert.Throws<DocumentValidationException>(() => Importer.Import(pptx, new PptxImportOptions(Slide: 3)));
        Assert.Contains("tiene 1", error.Message);
    }
}
