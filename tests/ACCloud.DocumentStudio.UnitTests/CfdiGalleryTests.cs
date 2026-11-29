using System.Text.Json;
using System.Text.Json.Nodes;
using ACCloud.DocumentStudio.Api.Controllers;
using ACCloud.DocumentStudio.Renderer.Services;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Cfdi;
using ACCloud.DocumentStudio.TemplateEngine.Models;
using ACCloud.DocumentStudio.TemplateEngine.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;

namespace ACCloud.DocumentStudio.UnitTests;

/// <summary>Fase 6: complementos, galería de plantillas CFDI, XML adjunto y fondos.</summary>
public class CfdiGalleryTests
{
    static CfdiGalleryTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    private static TemplateDefinition Template(string name) => TemplateJson.Deserialize(Sample($"{name}.json"));

    private static readonly TemplateCompiler Compiler = new(new TemplateResolver());

    private static async Task<byte[]> RenderAsync(TemplateDefinition template, JsonNode data)
    {
        var renderer = new QuestPdfRenderer(new HttpImageLoader(new HttpClient()));
        return await renderer.RenderAsync(Compiler.Compile(template, JsonSerializer.SerializeToElement(data)));
    }

    private static string Text(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join("\n", document.GetPages().Select(p => p.Text));
    }

    // ---------------- Convertidor ----------------

    [Fact]
    public void Credit_Note_Lists_Related_Cfdi_With_Description()
    {
        var data = CfdiXmlConverter.Convert(Sample("nota-credito-ejemplo.xml"));
        var related = data["relacionadosLista"]!.AsArray().Single()!;

        Assert.Equal("E", (string?)data["tipoDeComprobante"]);
        Assert.Equal("01", (string?)related["tipoRelacion"]);
        Assert.Equal("Nota de crédito de los documentos relacionados", (string?)related["tipoRelacionDesc"]);
        Assert.Equal("9F0BC627-E727-45F1-AE85-4CDA9AA986F3", (string?)related["uuid"]);
        Assert.Equal("Nota de crédito de los documentos relacionados", (string?)data["relacionados"]![0]!["tipoRelacionDesc"]);
        Assert.Null(data["complementoPago"]);
        Assert.Null(data["nomina"]);
    }

    [Fact]
    public void Payment_Complement_Is_Converted_And_Flattened()
    {
        var pagos = CfdiXmlConverter.Convert(Sample("pago-ejemplo.xml"))["complementoPago"]!;
        var list = pagos["pagos"]!.AsArray();
        var docs = pagos["documentos"]!.AsArray();

        Assert.Equal("2.0", (string?)pagos["version"]);
        Assert.Equal(151635.83m, (decimal)pagos["totales"]!["montoTotalPagos"]!);
        Assert.Equal(20915.29m, (decimal)pagos["totales"]!["totalTrasladosImpuestoIVA16"]!);
        Assert.Equal("CIENTO CINCUENTA Y UN MIL SEISCIENTOS TREINTA Y CINCO PESOS 83/100 M.N.", (string?)pagos["montoTotalConLetra"]);

        Assert.Equal(2, list.Count);
        Assert.Equal("03 ", $"{(string?)list[0]!["formaDePagoP"]} ");
        Assert.Equal("Transferencia electrónica de fondos", (string?)list[0]!["formaDePagoPDesc"]);
        Assert.Equal(2, (int)list[1]!["documentos"]!);

        // Un renglón por documento, con el número de su pago.
        Assert.Equal(3, docs.Count);
        Assert.Equal([1, 2, 2], docs.Select(d => (int)d!["numPago"]!));
        Assert.Equal(0m, (decimal)docs[1]!["impSaldoInsoluto"]!);
        Assert.Equal("1031", (string?)docs[2]!["folio"]);
    }

    [Fact]
    public void Payroll_Complement_Is_Converted_With_Catalogs_And_Net()
    {
        var nomina = CfdiXmlConverter.Convert(Sample("nomina-ejemplo.xml"))["nomina"]!;
        var receptor = nomina["receptor"]!;

        Assert.Equal("Nómina ordinaria", (string?)nomina["tipoNominaDesc"]);
        Assert.Equal(12406.73m, (decimal)nomina["netoAPagar"]!);
        Assert.Equal("Quincenal", (string?)receptor["periodicidadPagoDesc"]);
        Assert.Equal("Contrato de trabajo por tiempo indeterminado", (string?)receptor["tipoContratoDesc"]);
        Assert.Equal("Sueldos", (string?)receptor["tipoRegimenDesc"]);
        Assert.Equal("P402W", (string?)receptor["antiguedad"]);
        Assert.Equal("B5510768108", (string?)nomina["emisor"]!["registroPatronal"]);

        var percepciones = nomina["percepciones"]!.AsArray();
        Assert.Equal(2, percepciones.Count);
        Assert.Equal(1500m, (decimal)percepciones[1]!["importe"]!); // gravado + exento
        Assert.Equal(3, nomina["deducciones"]!.AsArray().Count);
        Assert.Equal(250m, (decimal)nomina["otrosPagos"]![0]!["importe"]!);
        Assert.Equal(2382.02m, (decimal)nomina["totales"]!["totalImpuestosRetenidos"]!);
    }

    // ---------------- Galería ----------------

    [Theory]
    [InlineData("factura-ejemplo.xml", "cfdi-factura", "INGRESO", 2)]
    [InlineData("nota-credito-ejemplo.xml", "cfdi-nota-credito", "NOTA DE CRÉDITO", 1)]
    [InlineData("pago-ejemplo.xml", "cfdi-pago", "RECIBO ELECTRÓNICO DE PAGO", 1)]
    [InlineData("nomina-ejemplo.xml", "cfdi-nomina", "RECIBO DE NÓMINA", 1)]
    [InlineData("traslado-ejemplo.xml", "cfdi-traslado", "COMPROBANTE DE TRASLADO", 1)]
    public async Task Each_Gallery_Template_Renders_Its_Sample(string xml, string template, string title, int pages)
    {
        var data = CfdiXmlConverter.Convert(Sample(xml));

        var pdf = await RenderAsync(Template(template), data);

        using var document = PdfDocument.Open(pdf);
        Assert.Equal(pages, document.NumberOfPages);
        Assert.Contains(title, document.GetPage(1).Text);
        Assert.Contains((string)data["timbre"]!["uuid"]!, string.Join("", document.GetPages().Select(p => p.Text)));
    }

    [Fact]
    public async Task Payroll_And_Payment_Show_Their_Amounts()
    {
        var nomina = Text(await RenderAsync(Template("cfdi-nomina"), CfdiXmlConverter.Convert(Sample("nomina-ejemplo.xml"))));
        Assert.Contains("NETO A PAGAR", nomina);
        Assert.Contains("$12,406.73", nomina);
        Assert.Contains("Fondo de ahorro", nomina);
        Assert.Contains("DOCE MIL CUATROCIENTOS SEIS PESOS 73/100 M.N.", nomina);

        var pago = Text(await RenderAsync(Template("cfdi-pago"), CfdiXmlConverter.Convert(Sample("pago-ejemplo.xml"))));
        Assert.Contains("$151,635.83", pago);
        Assert.Contains("C5A1E7F0-2B6D-4E8A-9F31-7D0B5C2A9E14", pago);
        Assert.Contains("SPEI 791203", pago);
    }

    [Fact]
    public async Task Payroll_Shows_Employment_Subsidy_Caused()
    {
        // Como en los recibos reales: el subsidio se paga en 0 pero se informa lo causado.
        var xml = Sample("nomina-ejemplo.xml").Replace(
            """<nomina12:OtroPago TipoOtroPago="999" Clave="OP999" Concepto="Reembolso de gastos" Importe="250.00"/>""",
            """<nomina12:OtroPago TipoOtroPago="002" Clave="999" Concepto="Subsidio para el empleo" Importe="0.00"><nomina12:SubsidioAlEmpleo SubsidioCausado="267.82"/></nomina12:OtroPago>""");

        var data = CfdiXmlConverter.Convert(xml);
        Assert.Equal(267.82m, (decimal)data["nomina"]!["otrosPagos"]![0]!["subsidioCausado"]!);

        var text = Text(await RenderAsync(Template("cfdi-nomina"), data));
        Assert.Contains("(subsidio causado: $267.82)", text);
    }

    [Fact]
    public async Task Transfer_Has_No_Prices_Only_Goods()
    {
        var text = Text(await RenderAsync(Template("cfdi-traslado"), CfdiXmlConverter.Convert(Sample("traslado-ejemplo.xml"))));

        Assert.Contains("Partidas: 3", text);
        Assert.Contains("Total de unidades: 16", text);
        Assert.Contains("CJ-60X40", text);
        Assert.Contains("05 - Traslados de mercancías facturados previamente", text);
        Assert.DoesNotContain("P. unitario", text);
    }

    [Theory]
    // descuento, IVA, retenciones → posición Y (mm) esperada de cada renglón visible; null = no se ve.
    [InlineData(false, true, false, 8f, null)]
    [InlineData(true, true, false, 13f, null)]
    [InlineData(false, true, true, 8f, 13f)]
    [InlineData(true, true, true, 13f, 18f)]
    [InlineData(false, false, true, null, 8f)]
    [InlineData(true, false, true, null, 13f)]
    public void Invoice_Totals_Have_No_Empty_Rows(bool discount, bool iva, bool withholding, float? ivaY, float? withholdingY)
    {
        var data = new JsonObject
        {
            ["subTotal"] = 100m,
            ["descuento"] = discount ? 10m : null,
            ["total"] = 106m,
            ["impuestos"] = new JsonObject
            {
                ["ivaTrasladado"] = iva ? 16m : null,
                ["totalImpuestosRetenidos"] = withholding ? 10m : null
            }
        };

        foreach (var template in new[] { "cfdi-factura", "cfdi-nota-credito" })
        {
            var document = Compiler.Compile(Template(template), JsonSerializer.SerializeToElement(data));
            var totals = document.Body.Single(b => b.Elements.OfType<ACCloud.DocumentStudio.Rendering.Abstractions.Models.RenderTextElement>().Any(e => e.Text == "Subtotal"));
            var labels = totals.Elements.OfType<ACCloud.DocumentStudio.Rendering.Abstractions.Models.RenderTextElement>().ToList();

            Assert.Equal(ivaY, labels.SingleOrDefault(e => e.Text == "IVA trasladado")?.Y);
            Assert.Equal(withholdingY, labels.SingleOrDefault(e => e.Text == "Impuestos retenidos")?.Y);
            Assert.Equal(discount ? 8f : null, labels.SingleOrDefault(e => e.Text == "Descuento")?.Y);
        }
    }

    [Theory]
    [InlineData("I", "cfdi-factura")]
    [InlineData("T", "cfdi-traslado")]
    [InlineData(null, "cfdi-factura")]
    [InlineData("E", "cfdi-nota-credito")]
    [InlineData("P", "cfdi-pago")]
    [InlineData("N", "cfdi-nomina")]
    public void Default_Template_Follows_Voucher_Type(string? type, string expected)
    {
        Assert.Equal(expected, CfdiController.TemplateFor(type));
    }

    // ---------------- XML adjunto ----------------

    [Fact]
    public void Attachment_Is_Embedded_In_The_Pdf()
    {
        var xml = Sample("pago-ejemplo.xml");
        var pdf = new QuestPdfOperations().Process(
            [PdfOperationsTests.Pdf("uno")],
            new PdfProcessingOptions(Attachments: [new PdfAttachment("pago.xml", System.Text.Encoding.UTF8.GetBytes(xml), "application/xml", "CFDI")]));

        using var document = PdfDocument.Open(pdf);
        Assert.True(document.Advanced.TryGetEmbeddedFiles(out var files));
        var file = Assert.Single(files);
        Assert.Equal("pago.xml", file.Name);
        Assert.Equal(xml, System.Text.Encoding.UTF8.GetString(file.Bytes.ToArray()));
    }

    // ---------------- Fondos ----------------

    private static TemplateDefinition WithText(string value) => new()
    {
        Sections = { new SectionDefinition { Height = 20, Elements = { new TextElementDefinition { Value = value, Width = 80, Height = 8 } } } }
    };

    [Fact]
    public async Task Background_Pdf_Goes_Under_Every_Page()
    {
        var form = PdfOperationsTests.Pdf("FORMATO OFICIAL");
        var template = WithText("Campo llenado");
        template.Page.BackgroundPdf = "data:application/pdf;base64," + Convert.ToBase64String(form);

        var text = Text(await RenderAsync(template, new JsonObject()));

        Assert.Contains("FORMATO OFICIAL", text);
        Assert.Contains("Campo llenado", text);
    }

    [Fact]
    public async Task Background_Image_Is_Drawn_On_The_Page()
    {
        var png = Document.Create(c => c.Page(p => { p.Size(100, 100); p.PageColor("#FF0000"); p.Content().Text(""); }))
            .GenerateImages(new ImageGenerationSettings { RasterDpi = 36 }).First();
        var template = WithText("Encima del fondo");
        template.Page.Background = Convert.ToBase64String(png);

        var pdf = await RenderAsync(template, new JsonObject());

        using var document = PdfDocument.Open(pdf);
        Assert.NotEmpty(document.GetPage(1).GetImages());
        Assert.Contains("Encima del fondo", document.GetPage(1).Text);
    }

    [Theory]
    [InlineData("background", "no-es-imagen")]
    [InlineData("backgroundPdf", "bm8tZXMtcGRm")] // "no-es-pdf" en base64
    public async Task Invalid_Background_Is_A_Validation_Error(string property, string value)
    {
        var template = WithText("x");
        if (property == "background") template.Page.Background = value;
        else template.Page.BackgroundPdf = value;

        await Assert.ThrowsAsync<DocumentValidationException>(() => RenderAsync(template, new JsonObject()));
    }

    [Fact]
    public void Background_Supports_Expressions()
    {
        var template = WithText("x");
        template.Page.Background = "{{data.fondo}}";

        var document = Compiler.Compile(template, JsonSerializer.SerializeToElement(new { fondo = "https://example.com/f.png" }));

        Assert.Equal("https://example.com/f.png", document.BackgroundImage);
        Assert.Null(document.BackgroundPdf);
    }
}
