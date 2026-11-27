namespace ACCloud.DocumentStudio.TemplateEngine.Cfdi;

/// <summary>
/// Descripciones de los catálogos del SAT más usados en la representación
/// impresa. Solo se usan para mostrar texto; no validan el CFDI.
/// </summary>
public static class CfdiCatalogs
{
    public static readonly IReadOnlyDictionary<string, string> FormaPago = new Dictionary<string, string>
    {
        ["01"] = "Efectivo",
        ["02"] = "Cheque nominativo",
        ["03"] = "Transferencia electrónica de fondos",
        ["04"] = "Tarjeta de crédito",
        ["05"] = "Monedero electrónico",
        ["06"] = "Dinero electrónico",
        ["08"] = "Vales de despensa",
        ["12"] = "Dación en pago",
        ["13"] = "Pago por subrogación",
        ["14"] = "Pago por consignación",
        ["15"] = "Condonación",
        ["17"] = "Compensación",
        ["23"] = "Novación",
        ["24"] = "Confusión",
        ["25"] = "Remisión de deuda",
        ["26"] = "Prescripción o caducidad",
        ["27"] = "A satisfacción del acreedor",
        ["28"] = "Tarjeta de débito",
        ["29"] = "Tarjeta de servicios",
        ["30"] = "Aplicación de anticipos",
        ["31"] = "Intermediario pagos",
        ["99"] = "Por definir"
    };

    public static readonly IReadOnlyDictionary<string, string> MetodoPago = new Dictionary<string, string>
    {
        ["PUE"] = "Pago en una sola exhibición",
        ["PPD"] = "Pago en parcialidades o diferido"
    };

    public static readonly IReadOnlyDictionary<string, string> TipoDeComprobante = new Dictionary<string, string>
    {
        ["I"] = "Ingreso",
        ["E"] = "Egreso",
        ["T"] = "Traslado",
        ["N"] = "Nómina",
        ["P"] = "Pago"
    };

    public static readonly IReadOnlyDictionary<string, string> UsoCfdi = new Dictionary<string, string>
    {
        ["G01"] = "Adquisición de mercancías",
        ["G02"] = "Devoluciones, descuentos o bonificaciones",
        ["G03"] = "Gastos en general",
        ["I01"] = "Construcciones",
        ["I02"] = "Mobiliario y equipo de oficina por inversiones",
        ["I03"] = "Equipo de transporte",
        ["I04"] = "Equipo de cómputo y accesorios",
        ["I05"] = "Dados, troqueles, moldes, matrices y herramental",
        ["I06"] = "Comunicaciones telefónicas",
        ["I07"] = "Comunicaciones satelitales",
        ["I08"] = "Otra maquinaria y equipo",
        ["D01"] = "Honorarios médicos, dentales y gastos hospitalarios",
        ["D02"] = "Gastos médicos por incapacidad o discapacidad",
        ["D03"] = "Gastos funerales",
        ["D04"] = "Donativos",
        ["D05"] = "Intereses reales efectivamente pagados por créditos hipotecarios (casa habitación)",
        ["D06"] = "Aportaciones voluntarias al SAR",
        ["D07"] = "Primas por seguros de gastos médicos",
        ["D08"] = "Gastos de transportación escolar obligatoria",
        ["D09"] = "Depósitos en cuentas para el ahorro, primas que tengan como base planes de pensiones",
        ["D10"] = "Pagos por servicios educativos (colegiaturas)",
        ["S01"] = "Sin efectos fiscales",
        ["CP01"] = "Pagos",
        ["CN01"] = "Nómina"
    };

    public static readonly IReadOnlyDictionary<string, string> RegimenFiscal = new Dictionary<string, string>
    {
        ["601"] = "General de Ley Personas Morales",
        ["603"] = "Personas Morales con Fines no Lucrativos",
        ["605"] = "Sueldos y Salarios e Ingresos Asimilados a Salarios",
        ["606"] = "Arrendamiento",
        ["607"] = "Régimen de Enajenación o Adquisición de Bienes",
        ["608"] = "Demás ingresos",
        ["610"] = "Residentes en el Extranjero sin Establecimiento Permanente en México",
        ["611"] = "Ingresos por Dividendos (socios y accionistas)",
        ["612"] = "Personas Físicas con Actividades Empresariales y Profesionales",
        ["614"] = "Ingresos por intereses",
        ["615"] = "Régimen de los ingresos por obtención de premios",
        ["616"] = "Sin obligaciones fiscales",
        ["620"] = "Sociedades Cooperativas de Producción que optan por diferir sus ingresos",
        ["621"] = "Incorporación Fiscal",
        ["622"] = "Actividades Agrícolas, Ganaderas, Silvícolas y Pesqueras",
        ["623"] = "Opcional para Grupos de Sociedades",
        ["624"] = "Coordinados",
        ["625"] = "Régimen de las Actividades Empresariales con ingresos a través de Plataformas Tecnológicas",
        ["626"] = "Régimen Simplificado de Confianza"
    };

    public static readonly IReadOnlyDictionary<string, string> Impuesto = new Dictionary<string, string>
    {
        ["001"] = "ISR",
        ["002"] = "IVA",
        ["003"] = "IEPS"
    };

    public static readonly IReadOnlyDictionary<string, string> ObjetoImp = new Dictionary<string, string>
    {
        ["01"] = "No objeto de impuesto",
        ["02"] = "Sí objeto de impuesto",
        ["03"] = "Sí objeto del impuesto y no obligado al desglose",
        ["04"] = "Sí objeto del impuesto y no causa impuesto",
        ["05"] = "Sí objeto del impuesto, IVA crédito PODEBI"
    };

    /// <summary>c_TipoRelacion (CFDI 4.0).</summary>
    public static readonly IReadOnlyDictionary<string, string> TipoRelacion = new Dictionary<string, string>
    {
        ["01"] = "Nota de crédito de los documentos relacionados",
        ["02"] = "Nota de débito de los documentos relacionados",
        ["03"] = "Devolución de mercancía sobre facturas o traslados previos",
        ["04"] = "Sustitución de los CFDI previos",
        ["05"] = "Traslados de mercancías facturados previamente",
        ["06"] = "Factura generada por los traslados previos",
        ["07"] = "CFDI por aplicación de anticipo"
    };

    // ---- Complemento de nómina 1.2 ----

    public static readonly IReadOnlyDictionary<string, string> TipoNomina = new Dictionary<string, string>
    {
        ["O"] = "Nómina ordinaria",
        ["E"] = "Nómina extraordinaria"
    };

    public static readonly IReadOnlyDictionary<string, string> PeriodicidadPago = new Dictionary<string, string>
    {
        ["01"] = "Diario",
        ["02"] = "Semanal",
        ["03"] = "Catorcenal",
        ["04"] = "Quincenal",
        ["05"] = "Mensual",
        ["06"] = "Bimestral",
        ["07"] = "Unidad obra",
        ["08"] = "Comisión",
        ["09"] = "Precio alzado",
        ["10"] = "Decenal",
        ["99"] = "Otra periodicidad"
    };

    public static readonly IReadOnlyDictionary<string, string> TipoContrato = new Dictionary<string, string>
    {
        ["01"] = "Contrato de trabajo por tiempo indeterminado",
        ["02"] = "Contrato de trabajo para obra determinada",
        ["03"] = "Contrato de trabajo por tiempo determinado",
        ["04"] = "Contrato de trabajo por temporada",
        ["05"] = "Contrato de trabajo sujeto a prueba",
        ["06"] = "Contrato de trabajo con capacitación inicial",
        ["07"] = "Modalidad de contratación por pago de hora laborada",
        ["08"] = "Modalidad de trabajo por comisión laboral",
        ["09"] = "Modalidades de contratación donde no existe relación de trabajo",
        ["10"] = "Jubilación, pensión, retiro",
        ["99"] = "Otro contrato"
    };

    public static readonly IReadOnlyDictionary<string, string> TipoJornada = new Dictionary<string, string>
    {
        ["01"] = "Diurna",
        ["02"] = "Nocturna",
        ["03"] = "Mixta",
        ["04"] = "Por hora",
        ["05"] = "Reducida",
        ["06"] = "Continuada",
        ["07"] = "Partida",
        ["08"] = "Por turnos",
        ["99"] = "Otra jornada"
    };

    public static readonly IReadOnlyDictionary<string, string> TipoRegimenNomina = new Dictionary<string, string>
    {
        ["02"] = "Sueldos",
        ["03"] = "Jubilados",
        ["04"] = "Pensionados",
        ["05"] = "Asimilados miembros sociedades cooperativas producción",
        ["06"] = "Asimilados integrantes sociedades asociaciones civiles",
        ["07"] = "Asimilados miembros consejos",
        ["08"] = "Asimilados comisionistas",
        ["09"] = "Asimilados honorarios",
        ["10"] = "Asimilados acciones",
        ["11"] = "Asimilados otros",
        ["12"] = "Jubilados o pensionados",
        ["13"] = "Indemnización o separación",
        ["99"] = "Otro régimen"
    };

    public static string? Describe(
        IReadOnlyDictionary<string, string> catalog,
        string? code)
    {
        return code is not null && catalog.TryGetValue(code, out var description)
            ? description
            : null;
    }
}
