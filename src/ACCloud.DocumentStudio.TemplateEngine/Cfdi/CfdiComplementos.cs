using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ACCloud.DocumentStudio.TemplateEngine.Expressions;
using static ACCloud.DocumentStudio.TemplateEngine.Cfdi.CfdiXmlConverter;

namespace ACCloud.DocumentStudio.TemplateEngine.Cfdi;

/// <summary>
/// Complementos de pago (Pagos 2.0, también lee 1.0) y de nómina (Nómina 1.2).
/// Los arreglos anidados del XML se aplanan además en listas de renglones,
/// porque una sección de plantilla repite un solo arreglo.
/// </summary>
internal static class CfdiComplementos
{
    /// <summary>
    /// data.complementoPago = { version, totales, pagos[], documentos[] }.
    /// documentos trae cada documento relacionado con los datos de su pago.
    /// </summary>
    public static JsonObject? Pagos(XElement? pagos)
    {
        if (pagos is null)
        {
            return null;
        }

        var list = new JsonArray();
        var documents = new JsonArray();
        var number = 0;

        foreach (var pago in Children(pagos, "Pago"))
        {
            number++;
            var docs = Children(pago, "DoctoRelacionado").ToList();

            list.Add(new JsonObject
            {
                ["numero"] = number,
                ["fechaPago"] = Str(pago, "FechaPago"),
                ["formaDePagoP"] = Str(pago, "FormaDePagoP"),
                ["formaDePagoPDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.FormaPago, Attr(pago, "FormaDePagoP")),
                ["monedaP"] = Str(pago, "MonedaP"),
                ["tipoCambioP"] = Num(pago, "TipoCambioP"),
                ["monto"] = Num(pago, "Monto"),
                ["montoConLetra"] = AmountInWords(Attr(pago, "Monto"), Attr(pago, "MonedaP")),
                ["numOperacion"] = Str(pago, "NumOperacion"),
                ["rfcEmisorCtaOrd"] = Str(pago, "RfcEmisorCtaOrd"),
                ["nomBancoOrdExt"] = Str(pago, "NomBancoOrdExt"),
                ["ctaOrdenante"] = Str(pago, "CtaOrdenante"),
                ["rfcEmisorCtaBen"] = Str(pago, "RfcEmisorCtaBen"),
                ["ctaBeneficiario"] = Str(pago, "CtaBeneficiario"),
                ["documentos"] = docs.Count
            });

            foreach (var doc in docs)
            {
                documents.Add(new JsonObject
                {
                    ["numPago"] = number,
                    ["fechaPago"] = Str(pago, "FechaPago"),
                    ["idDocumento"] = Str(doc, "IdDocumento"),
                    ["serie"] = Str(doc, "Serie"),
                    ["folio"] = Str(doc, "Folio"),
                    ["monedaDR"] = Str(doc, "MonedaDR"),
                    ["equivalenciaDR"] = Num(doc, "EquivalenciaDR"),
                    ["metodoDePagoDR"] = Str(doc, "MetodoDePagoDR"),
                    ["numParcialidad"] = Num(doc, "NumParcialidad"),
                    ["impSaldoAnt"] = Num(doc, "ImpSaldoAnt"),
                    ["impPagado"] = Num(doc, "ImpPagado"),
                    ["impSaldoInsoluto"] = Num(doc, "ImpSaldoInsoluto"),
                    ["objetoImpDR"] = Str(doc, "ObjetoImpDR")
                });
            }
        }

        var totales = Child(pagos, "Totales");

        return new JsonObject
        {
            ["version"] = Str(pagos, "Version"),
            ["totales"] = totales is null ? null : NumericAttributes(totales),

            // Los totales del complemento siempre están en pesos.
            ["montoTotalConLetra"] = AmountInWords(Attr(totales, "MontoTotalPagos"), "MXN"),
            ["pagos"] = list,
            ["documentos"] = documents
        };
    }

    /// <summary>
    /// data.nomina = { datos del pago, emisor, receptor, totales, percepciones[],
    /// deducciones[], otrosPagos[], incapacidades[], netoAPagar }.
    /// </summary>
    public static JsonObject? Nomina(XElement? nomina)
    {
        if (nomina is null)
        {
            return null;
        }

        var emisor = Child(nomina, "Emisor");
        var receptor = Child(nomina, "Receptor");
        var percepciones = Child(nomina, "Percepciones");
        var deducciones = Child(nomina, "Deducciones");

        var percepcionesList = new JsonArray();
        foreach (var p in Children(percepciones, "Percepcion"))
        {
            var gravado = Decimal(Attr(p, "ImporteGravado"));
            var exento = Decimal(Attr(p, "ImporteExento"));

            percepcionesList.Add(new JsonObject
            {
                ["tipoPercepcion"] = Str(p, "TipoPercepcion"),
                ["clave"] = Str(p, "Clave"),
                ["concepto"] = Str(p, "Concepto"),
                ["importeGravado"] = gravado,
                ["importeExento"] = exento,
                ["importe"] = gravado + exento
            });
        }

        var deduccionesList = new JsonArray();
        foreach (var d in Children(deducciones, "Deduccion"))
        {
            deduccionesList.Add(new JsonObject
            {
                ["tipoDeduccion"] = Str(d, "TipoDeduccion"),
                ["clave"] = Str(d, "Clave"),
                ["concepto"] = Str(d, "Concepto"),
                ["importe"] = Num(d, "Importe")
            });
        }

        var otrosPagos = new JsonArray();
        foreach (var o in Children(Child(nomina, "OtrosPagos"), "OtroPago"))
        {
            otrosPagos.Add(new JsonObject
            {
                ["tipoOtroPago"] = Str(o, "TipoOtroPago"),
                ["clave"] = Str(o, "Clave"),
                ["concepto"] = Str(o, "Concepto"),
                ["importe"] = Num(o, "Importe"),
                ["subsidioCausado"] = Num(Child(o, "SubsidioAlEmpleo"), "SubsidioCausado")
            });
        }

        var incapacidades = new JsonArray();
        foreach (var i in Children(Child(nomina, "Incapacidades"), "Incapacidad"))
        {
            incapacidades.Add(new JsonObject
            {
                ["diasIncapacidad"] = Num(i, "DiasIncapacidad"),
                ["tipoIncapacidad"] = Str(i, "TipoIncapacidad"),
                ["importeMonetario"] = Num(i, "ImporteMonetario")
            });
        }

        var neto = Decimal(Attr(nomina, "TotalPercepciones"))
                   + Decimal(Attr(nomina, "TotalOtrosPagos"))
                   - Decimal(Attr(nomina, "TotalDeducciones"));

        return new JsonObject
        {
            ["version"] = Str(nomina, "Version"),
            ["tipoNomina"] = Str(nomina, "TipoNomina"),
            ["tipoNominaDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.TipoNomina, Attr(nomina, "TipoNomina")),
            ["fechaPago"] = Str(nomina, "FechaPago"),
            ["fechaInicialPago"] = Str(nomina, "FechaInicialPago"),
            ["fechaFinalPago"] = Str(nomina, "FechaFinalPago"),
            ["numDiasPagados"] = Num(nomina, "NumDiasPagados"),
            ["totalPercepciones"] = Num(nomina, "TotalPercepciones"),
            ["totalDeducciones"] = Num(nomina, "TotalDeducciones"),
            ["totalOtrosPagos"] = Num(nomina, "TotalOtrosPagos"),
            ["netoAPagar"] = neto,
            ["emisor"] = new JsonObject
            {
                ["curp"] = Str(emisor, "Curp"),
                ["registroPatronal"] = Str(emisor, "RegistroPatronal"),
                ["rfcPatronOrigen"] = Str(emisor, "RfcPatronOrigen")
            },
            ["receptor"] = new JsonObject
            {
                ["curp"] = Str(receptor, "Curp"),
                ["numSeguridadSocial"] = Str(receptor, "NumSeguridadSocial"),
                ["fechaInicioRelLaboral"] = Str(receptor, "FechaInicioRelLaboral"),
                ["antiguedad"] = Str(receptor, "Antigüedad") ?? Str(receptor, "Antiguedad"),
                ["tipoContrato"] = Str(receptor, "TipoContrato"),
                ["tipoContratoDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.TipoContrato, Attr(receptor, "TipoContrato")),
                ["sindicalizado"] = Str(receptor, "Sindicalizado"),
                ["tipoJornada"] = Str(receptor, "TipoJornada"),
                ["tipoJornadaDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.TipoJornada, Attr(receptor, "TipoJornada")),
                ["tipoRegimen"] = Str(receptor, "TipoRegimen"),
                ["tipoRegimenDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.TipoRegimenNomina, Attr(receptor, "TipoRegimen")),
                ["numEmpleado"] = Str(receptor, "NumEmpleado"),
                ["departamento"] = Str(receptor, "Departamento"),
                ["puesto"] = Str(receptor, "Puesto"),
                ["riesgoPuesto"] = Str(receptor, "RiesgoPuesto"),
                ["periodicidadPago"] = Str(receptor, "PeriodicidadPago"),
                ["periodicidadPagoDesc"] = CfdiCatalogs.Describe(CfdiCatalogs.PeriodicidadPago, Attr(receptor, "PeriodicidadPago")),
                ["banco"] = Str(receptor, "Banco"),
                ["cuentaBancaria"] = Str(receptor, "CuentaBancaria"),
                ["salarioBaseCotApor"] = Num(receptor, "SalarioBaseCotApor"),
                ["salarioDiarioIntegrado"] = Num(receptor, "SalarioDiarioIntegrado"),
                ["claveEntFed"] = Str(receptor, "ClaveEntFed")
            },
            ["totales"] = new JsonObject
            {
                ["totalSueldos"] = Num(percepciones, "TotalSueldos"),
                ["totalSeparacionIndemnizacion"] = Num(percepciones, "TotalSeparacionIndemnizacion"),
                ["totalJubilacionPensionRetiro"] = Num(percepciones, "TotalJubilacionPensionRetiro"),
                ["totalGravado"] = Num(percepciones, "TotalGravado"),
                ["totalExento"] = Num(percepciones, "TotalExento"),
                ["totalOtrasDeducciones"] = Num(deducciones, "TotalOtrasDeducciones"),
                ["totalImpuestosRetenidos"] = Num(deducciones, "TotalImpuestosRetenidos")
            },
            ["percepciones"] = percepcionesList,
            ["deducciones"] = deduccionesList,
            ["otrosPagos"] = otrosPagos,
            ["incapacidades"] = incapacidades
        };
    }

    /// <summary>Todos los atributos como números (camelCase), p. ej. los de pago20:Totales.</summary>
    private static JsonObject NumericAttributes(XElement element)
    {
        var result = new JsonObject();

        foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            var name = attribute.Name.LocalName;
            var key = char.ToLowerInvariant(name[0]) + name[1..];

            result[key] = decimal.TryParse(attribute.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                ? JsonValue.Create(value)
                : JsonValue.Create(attribute.Value);
        }

        return result;
    }

    private static decimal Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? result : 0m;

    private static string? AmountInWords(string? amount, string? currency) =>
        decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? NumberToWordsEs.Amount(value, currency)
            : null;
}
