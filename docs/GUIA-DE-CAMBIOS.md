# Guía de cambios — ACCloud DocumentStudio

Lista los cambios que afectan a quien consume la API o trabaja en el código, con lo que hay que hacer en cada caso.
El detalle técnico y cronológico está en [BITACORA.md](BITACORA.md).

---

## 0.10.0 — 2026-11-28 — Plantillas de imagen e importación desde Canva

### Resumen

- **Plantillas de imagen** (`kind: "image"`): una sola página medida en píxeles, que la API entrega en **PNG** cuando la petición no indica formato.
- **Galería de imagen:** post de promoción (1080×1080), historia vertical (1080×1920), banner de evento (1600×900), certificado (2000×1414) y tarjeta de regalo (1200×600). Son diseños propios, hechos con formas, textos, QR y código de barras, sin fotos de stock. Las imágenes (logo, foto) se pasan en los datos.
- **Importar desde Canva:** hay dos vías.
  - Archivo PowerPoint (`.pptx`) descargado de Canva: la vía estable.
  - **Enlace de vista pública** (`canva.link/…`), como en CraftMyPDF. El enlace es una función oficial de Canva, pero el formato de los datos del diseño que trae su página no está documentado.
  - En las dos, textos, imágenes, formas y fondo se convierten en elementos editables.
- **Catálogo de la galería** con categoría, tipo, tamaño y miniatura generada con el motor real.
- **Corrección de fuentes:** elegir **Arial, Times New Roman o Courier New** en el editor hacía fallar la generación desde QuestPDF 2026.9. Ahora funcionan, y una fuente que no está instalada se reemplaza por la predeterminada en lugar de dar error.

### ⚠️ Cambio de comportamiento: formato por defecto de `POST /api/v1/documents`

| Antes (0.9) | Ahora (0.10) |
|---|---|
| Sin `format` siempre `pdf` | Sin `format`: `png` en plantillas de imagen y `pdf` en las demás |

Las plantillas existentes son todas de documento, así que no cambia nada para ellas. Para obtener el PDF de una plantilla de imagen, envía `format: "pdf"`. Con `dpi: 192` el PNG sale al doble de resolución.

### Plantillas de imagen

```json
{
  "kind": "image",
  "page": { "width": 285.75, "height": 285.75, "margin": { "top": 0, "right": 0, "bottom": 0, "left": 0 } },
  "sections": [ { "name": "diseño", "height": 285.75, "elements": [ … ] } ]
}
```

- Las medidas siguen en mm: **1 px = 25.4 / 96 mm** (1080 px = 285.75 mm). El editor muestra y cambia el tamaño en píxeles.
- El PNG mide exactamente el número de píxeles redondeado. QuestPDF truncaba (1599.99 → 1599); ahora la página se ajusta hacia arriba al píxel entero.

### Endpoints nuevos

| Método | Ruta | Qué hace |
|---|---|---|
| GET | `/api/templates/builtin/catalog` | Galería: `name`, `label`, `category` (CFDI, Imagen), `description`, `kind`, `widthMm`/`heightMm` y, en las de imagen, `widthPx`/`heightPx` |
| GET | `/api/templates/builtin/{name}/sample-data` | Datos de prueba de una plantilla incluida (204 si no tiene) |
| POST | `/api/v1/templates/import/pptx` | Formulario multipart. Campos: `file` (.pptx, hasta 30 MB), `name`, `kind` (`image` por defecto, o `document`), `slide` (desde 1) y `bindTexts` (por defecto `true`). Responde 201 con `template`, `warnings` y `slideCount` |

### Importación de PowerPoint / Canva

- **Cómo descargar de Canva:** Compartir → Descargar → Tipo de archivo: Microsoft PowerPoint. Se importa una diapositiva (página del diseño) por plantilla.
- **Se convierten:**
  - Cuadros de texto: tamaño, negritas, cursivas, color, alineación horizontal y vertical, y márgenes internos.
  - Imágenes PNG, JPG y GIF, incrustadas como data URI (hasta 5 MB cada una).
  - Rectángulos, rectángulos redondeados, círculos y líneas.
  - Grupos, con su escala y posición.
  - Fondo de color o de imagen.
  - Colores del tema.
- **Con `bindTexts`:** cada texto se vuelve un campo (`¡Gran venta de invierno!` → `{{data.gran_venta_de}}`), y el texto original queda en los datos de prueba.
- **Se aproxima u omite, con aviso en `warnings`:**
  - Rotación.
  - Recortes de imagen.
  - Degradados: se usa su primer color.
  - Formas especiales: se dibujan como rectángulo.
  - Tablas y gráficas.
  - Imágenes SVG o EMF.
  - Varios estilos dentro de un mismo texto: se usa el primero.
- **Fuentes:** las de Canva normalmente no están instaladas en el servidor y se dibujan con la fuente predeterminada. El aviso dice cuáles usa el diseño.

### Importación por enlace público de Canva

`POST /api/v1/templates/import/canva-link` con JSON. Responde 201 con `template`, `warnings` y `slideCount`, igual que `import/pptx`.

```json
{ "url": "https://www.canva.link/…", "name": "opcional", "kind": "image", "page": 1, "bindTexts": true }
```

- **Enlaces que acepta:**
  - `https://canva.link/…` (el de "Copiar el enlace"): redirige a `…/edit`, que Canva no entrega sin sesión (403). El importador sigue las redirecciones a mano: cada salto debe ser https y de Canva, y el enlace del diseño se cambia a `/view`.
  - `https://www.canva.com/design/{id}/{código}/view`.
  - También `…/edit`, que se convierte en `/view`.
  - Un enlace sin código de acceso o de otro dominio da 400.
- **Cómo funciona:**
  - La página pública de Canva incluye, para dibujar el diseño, un `JSON.parse('…')` en `window['bootstrap']`. De ahí salen el documento (formato compacto de Canva), las URLs de las imágenes y los nombres de las fuentes.
  - La cadena se decodifica sin ejecutar código de la página.
  - Las imágenes se descargan solo de dominios de Canva, con el cliente protegido contra SSRF.
- **Qué se convierte:**
  - Textos: posición, tamaño, color, alineación, negritas, mayúsculas y fuente.
  - Imágenes, con su recorte: se importa la foto completa.
  - Rectángulos y círculos con relleno o contorno.
  - Fondo de color o de imagen.
  - El nombre por defecto es el título del diseño.
- **Igual que con el .pptx, se aproxima con aviso:** rotación, transparencia, volteo, formas complejas, ilustraciones SVG, gráficas, tablas y fuentes no instaladas.
- **Riesgo:** el enlace es oficial, pero Canva no documenta el formato de los datos de su página ni ofrece una API que entregue el diseño desde un enlace. Si Canva cambia su página, la importación responde 400 con "No se encontró el diseño en la página de Canva…". Mientras tanto, la vía `.pptx` sigue funcionando. Se probó con un diseño real del usuario: un A4 con fondo de textura, hojas giradas, QR y cuatro textos. El resultado quedó en las mismas posiciones que la vista previa de Canva.

### Dashboard y editor

- **Nueva plantilla:** filtros Todas, Documentos, CFDI e Imagen, y tarjetas con miniatura y tamaño. "Imagen en blanco" ofrece tamaños predefinidos (post, historia, banner, enlace, certificado) o uno personalizado en px.
- **Plantillas, Inicio rápido:** tres tarjetas nuevas: **Plantilla de imagen**, **Enlace de Canva** e **Importar desde Canva (.pptx)**. Las de Canva abren un modal con instrucciones, tipo de plantilla, página del diseño y la opción de convertir los textos en campos; la del enlace avisa que es una vía no oficial.
- **Inicio:** la galería muestra CFDI e imágenes con miniaturas.
- **Editor:**
  - En las propiedades de la página se elige la salida, Documento (PDF) o Imagen (PNG), y el tamaño en px.
  - La vista previa tiene **Descargar PNG** en tamaño real.

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| `TemplateDefinition` sin tipo | `Kind`, `IsImage`, `DefaultFormat()`, `PixelsToMm()`, `ImageDpi = 96` |
| `CreateDocumentRequest.Format = "pdf"` | `string? Format`. `DocumentService` lo resuelve después de cargar la plantilla |
| `PageSizes` interno | Público (lo usa el catálogo) |
| — | `Templates/Catalog/catalog.json` y `BuiltInTemplateProvider.Catalog`; contrato `BuiltInTemplateInfo` |
| — | `IPptxTemplateImporter` y `ICanvaLinkImporter` (Application); `PptxTemplateImporter` (con `DocumentFormat.OpenXml` 3.5.1, MIT), `CanvaLinkImporter` (cliente HTTP `canva` con `SafeNetworkHandler`) e `ImportFieldNames` (Infrastructure); contratos `ImportedTemplateResponse` e `ImportCanvaLinkRequest` |
| `QuestPdfRenderer` sin fuentes del sistema | `UseEnvironmentFonts = true`; reintento sin las fuentes que faltan (`WithFontFallback`); `SnapToPixels` en PNG |
| Editor: `BUILT_IN` fijo en el código | `useCatalog()`, `GalleryThumb`, `CanvaImportModal`; `model.ts` con `emptyImageDefinition`, `resizeImage`, `IMAGE_PRESETS` |
| Pruebas | `ImageTemplatesTests` (tamaño exacto de las 5 imágenes, fuentes del editor, importador con un .pptx generado en la prueba), `CanvaLinkImporterTests` (página sintética con el formato de Canva: enlaces aceptados y rechazados, posiciones, estilos, recortes, imágenes solo de Canva, redirección fuera de Canva, escapes de JavaScript) e `ImageTemplatesPostgresTests` (catálogo, PNG por defecto, importación por la API). 273 en total |

---

## 0.9.0 — 2026-11-28 — Fase 7: cola durable, archivos en PostgreSQL, SSRF, servicio de Windows e Inicio del dashboard

### Resumen

- **Cola de trabajos en PostgreSQL.** Ya no se usa la cola en memoria (Channels). Los trabajos asíncronos sobreviven a un reinicio y varias instancias de la API pueden repartírselos.
- **Archivos generados en PostgreSQL** (`Storage:Provider = postgres`, el valor por defecto). Cualquier instancia sirve las URLs firmadas. El disco local sigue disponible con `Provider = local`.
- **Imágenes y fondos por URL protegidos contra SSRF**, igual que los webhooks.
- **Totales de la factura y la nota de crédito sin renglones vacíos** cuando no hay descuento, IVA o retenciones.
- **Publicación como servicio de Windows** con los scripts de `deploy/`.
- **Dashboard: pestaña Inicio** (nueva pantalla de entrada) y endpoint **`GET /api/v1/jobs`** para listar trabajos recientes.

### ⚠️ Cambio de comportamiento: imágenes y fondos de la red interna

| Antes (0.8) | Ahora (0.9) |
|---|---|
| Una imagen o fondo por URL se descargaba de cualquier dirección, incluso `localhost` o la red interna | Se rechazan las IPs privadas, de loopback y link-local. Se revisa la IP real de cada conexión, también después de cada redirección |

Si una plantilla usa imágenes de un servidor interno, hay dos opciones: subir la imagen como archivo (data URI) o activar `Images:AllowPrivateNetworks = true`. Esta segunda opción solo conviene si la API no la usan terceros. En `appsettings.Development.json` ya viene en `true`.

### Endpoint nuevo

| Método | Ruta | Qué hace |
|---|---|---|
| GET | `/api/v1/jobs?limit=20` | Trabajos asíncronos del workspace, del más nuevo al más viejo. `limit` acepta de 1 a 100 (20 por defecto). Cada elemento tiene la misma forma que `GET /api/v1/jobs/{id}` |

Solo aparecen los trabajos creados con `/api/v1/documents/async` y `/merge/async`. Las generaciones directas no se registran. Una sesión del editor limitada a una plantilla no puede usar este endpoint.

### Trabajos asíncronos

- Cada trabajo se guarda con su petición (`payload`) mientras está pendiente. Al terminar, la petición se borra.
- Para tomar un trabajo, una instancia lo **reserva** por `Jobs:LeaseMinutes`, con `FOR UPDATE SKIP LOCKED`.
- Si la instancia se cae, al vencer la reserva otra instancia lo retoma, hasta `Jobs:MaxAttempts` veces. Después se marca `Failed` con un mensaje que pide volver a enviarlo. En ese caso **no se envía webhook**: el cliente lo ve al consultar el trabajo.
- Al detenerse ordenadamente (por ejemplo, al reiniciar el servicio), el trabajo en curso se libera de inmediato y se retoma sin esperar a que venza la reserva. Esa vez sí cuenta como un intento.

### Configuración nueva

| Clave | Por defecto | Para qué |
|---|---|---|
| `Storage:Provider` | `postgres` | `postgres` o `local` (disco, una sola instancia) |
| `Jobs:PollIntervalSeconds` | 2 | Cada cuánto busca trabajos pendientes una instancia sin avisos |
| `Jobs:LeaseMinutes` | 10 | Tiempo de la reserva de un trabajo; si vence, otra instancia lo retoma |
| `Jobs:MaxAttempts` | 3 | Veces que se intenta un trabajo interrumpido antes de marcarlo `Failed` |
| `Images:AllowPrivateNetworks` | `false` | Permite imágenes y fondos de la red interna |

**Migración:** `20261127185305_DurableJobQueueAndFiles` agrega `attempts`, `locked_until` y `payload` a `document_jobs`, y crea la tabla `generated_files`.

### Publicar como servicio de Windows

1. `deploy\publish.ps1 -ConnectionString "Host=…;Database=documentstudio_prod;Username=documentstudio_app;Password=…"` (no requiere administrador). Hace estos pasos:
   - Compila en Release y también el editor.
   - Copia todo a `C:\ACCloud\DocumentStudio\app`.
   - La primera vez crea `appsettings.Production.json` con claves aleatorias.
   - Aplica las migraciones con `efbundle.exe`.
   - Si el servicio ya existe, lo detiene y lo vuelve a arrancar. Para eso hace falta PowerShell como administrador.
2. `deploy\install-service.ps1`, como administrador y una sola vez. Instala el servicio **ACCloud.DocumentStudio** con inicio automático, cuenta `LocalService` y reinicio si falla. También limita quién puede leer la configuración y la carpeta `secrets`.
3. `deploy\uninstall-service.ps1` lo quita.

Por defecto escucha en `http://localhost:8080`. La raíz `/` responde 401 porque no hay página ahí. El dashboard está en `/editor/` y la referencia de la API en `/swagger`.

**Claves:** los endpoints `/api/admin/*` usan el header **`X-Admin-Key`** con `Admin:ApiKey`. El resto de la API y el login del dashboard usan una key de workspace (`X-API-Key`). La clave de administrador **no** sirve para entrar al editor.

### Dashboard: pestaña Inicio

Es la nueva pantalla de entrada. Tiene cuatro secciones:

- **Guía de inicio:** cuatro pasos (crear, diseñar, publicar, generar) que se marcan solos según el avance del workspace. Se puede ocultar cuando ya hay plantillas.
- **Galería CFDI** en tarjetas: un clic crea una copia de la plantilla y la abre en el editor.
- **Actividad reciente:** los últimos 10 trabajos, con su estado y el enlace al archivo mientras no venza. Al lado, las plantillas modificadas más recientemente.
- **Integración por API:** acceso a las API keys, enlace a `/swagger` y ejemplos de `curl` listos para copiar. Hay uno para una plantilla publicada y otro para un XML CFDI.

### Dashboard: pestaña Plantillas rediseñada

- **Recursos:** enlaces a la guía de inicio, la galería, las API keys, la referencia de la API y los ejemplos.
- **Inicio rápido:** cuatro tarjetas:
  - **Plantilla en blanco**.
  - **Desde la galería CFDI**: abre el modal con la primera plantilla de la galería ya elegida.
  - **Formato oficial con fondo**: plantilla en blanco con la indicación de dónde subir el PDF o la imagen.
  - **Importar plantilla**.
- **Búsqueda** por nombre, descripción o ID (el ID se filtra en el navegador entre las primeras 100).
- **Acciones en bloque** sobre las plantillas seleccionadas: Archivar, Exportar, Importar y Actualizar.
- **Tabla:** casilla de selección, ID corto (clic para copiar el completo), fecha relativa ("hace 2 h") y acciones Duplicar, Incrustar, Archivar y Editar.
- **Exportar e importar:**
  - Exportar descarga un `.json` con `format: "documentstudio-template"`: nombre, descripción, definición y datos de prueba. Con varias plantillas seleccionadas, el archivo trae un arreglo.
  - Importar acepta ese archivo y crea las plantillas como borradores. Sirve para pasar plantillas entre workspaces.
- **Duplicar** crea "Copia de …" como borrador. Todo esto usa los endpoints que ya existían: no hay cambios en la API.

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| `ChannelDocumentJobQueue` / `IDocumentJobQueue` | Eliminados. `IDocumentJobSignal` (`DocumentJobSignal`) avisa al worker local; el trabajo vive en la base |
| `IDocumentJobRepository` | Además `ClaimNextAsync`, `CountQueuedAsync`, `FailAbandonedAsync` y `ListRecentAsync` |
| `DocumentJob` | `Payload`, `LockedUntil`, `Attempts`, `Interrupt()`; `MarkRunning` acepta un lease vencido |
| `IDocumentJobService` | Además `ListRecentAsync(limit, baseUrl)` |
| `IFileStorage` singleton (`LocalFileStorage`) | `PostgresFileStorage` (scoped, tabla `generated_files`) o `LocalFileStorage`, según `Storage:Provider`. `ExpiredFileCleanupService` crea su propio scope |
| Infrastructure no dependía de Persistence | Infrastructure → Persistence (para `PostgresFileStorage`) |
| `HttpImageLoader` sin filtro de red | Usa `SafeNetworkHandler` (`Images:AllowPrivateNetworks`), con redirecciones verificadas |
| `WebApplication.CreateBuilder(args)` | `UseWindowsService`; como servicio, la raíz de contenido es la carpeta del ejecutable |
| Editor: `Dashboard.tsx` con todo | `dashboard/Home.tsx` (Inicio), `dashboard/Templates.tsx` (Plantillas) y `dashboard/shared.tsx` (`NewTemplateModal`, `StatusBadge`, `CopyBox`, `CodeBlock`, `BUILT_IN`) |
| Pruebas | Pruebas de la cola (lease, reintentos, interrupción), `JobQueuePostgresTests` (reparto entre workers con PostgreSQL real), `GET /api/v1/jobs` por workspace y los totales de la factura. 246 en total |

---

## 0.8.0 — 2026-11-28 — Fase 6: galería CFDI, XML adjunto y formatos con fondo

### Resumen

- **Galería CFDI completa:** además de la factura, plantillas incluidas de **nota de crédito**, **complemento de pago (Pagos 2.0)**, **recibo de nómina (Nómina 1.2)** y **comprobante de traslado**, todas con datos de prueba.
- El convertidor lee los complementos **Pagos 2.0** (también 1.0) y **Nómina 1.2**, y los **CFDI relacionados** con su tipo de relación.
- **`/api/cfdi/render` elige la plantilla sola** según el tipo de comprobante, si la petición no indica otra.
- **XML adjunto:** con `attachXml`, el XML del CFDI va incrustado en el PDF como archivo adjunto.
- **Formatos con fondo:** una plantilla puede usar una **imagen** (PNG/JPG) o un **PDF** existente como fondo de página, para llenar formatos oficiales con campos encima. El editor permite subirlos.

### ⚠️ Cambio de comportamiento: plantilla por defecto de `/api/cfdi/render`

| Antes (0.7) | Ahora (0.8) |
|---|---|
| Sin `templateId`, `template` ni `templateName`, siempre `cfdi-factura` | Según `TipoDeComprobante`: `I` → `cfdi-factura`, `E` → `cfdi-nota-credito`, `P` → `cfdi-pago`, `N` → `cfdi-nomina`, `T` → `cfdi-traslado` |

Si alguien imprimía pagos, nóminas o traslados con la plantilla de factura (salían casi vacíos o llenos de $0.00), ahora obtiene la correcta. Para forzar la anterior: `templateName: "cfdi-factura"`.

### Galería de plantillas incluidas

**Probadas con CFDI reales timbrados** de los cinco tipos (ingreso, egreso, pago, nómina y traslado) que proporcionó el usuario (no se guardan en el repositorio porque traen datos de contribuyentes). Cada uno salió con su plantilla automática, en una página, con los totales que trae el XML y el XML adjunto.

| Nombre | Para | Qué muestra |
|---|---|---|
| `cfdi-factura` | Ingreso / traslado | Conceptos, impuestos, totales, importe con letra |
| `cfdi-nota-credito` | Egreso | Lo de la factura más los **CFDI relacionados** (tipo de relación y UUID) |
| `cfdi-pago` | Pago | Pagos recibidos (fecha, forma, moneda, operación, monto), **documentos relacionados** (UUID, serie-folio, parcialidad, saldo anterior, pagado, insoluto), base e IVA 16 %, total pagado con letra |
| `cfdi-nomina` | Nómina | Empleado (RFC, CURP, NSS, puesto, contrato, jornada, SDI), periodo, percepciones (gravado/exento), otros pagos, deducciones, **neto a pagar** con letra |
| `cfdi-traslado` | Traslado | Mercancías que se transportan (cantidad, unidad, clave SAT, **no. de identificación**, descripción) **sin precios ni totales**: el traslado vale $0 por naturaleza. Partidas, total de unidades, leyenda y CFDI relacionados (p. ej. 05) |

- Todas comparten el encabezado del emisor, la caja de folio, el QR del SAT, los sellos, la cadena original y el pie.
- `GET /api/templates/builtin` lista las cinco.
- `POST /api/v1/templates/from-builtin` las copia con sus datos de prueba (`Templates/SampleData/`).
- En el editor aparecen en "Nueva plantilla".
- Ejemplos en `samples/cfdi/`: XML y PDF de los cinco tipos. Son datos ficticios con los RFC de prueba del SAT; los sellos no son válidos.

### Datos nuevos del convertidor (`POST /api/cfdi/data`)

**CFDI relacionados:**

- `data.relacionados[].tipoRelacionDesc` (nuevo);
- `data.relacionadosLista[]`: un renglón por UUID, `{ tipoRelacion, tipoRelacionDesc, uuid }`. Sirve para repetir una sección, porque las plantillas no anidan arreglos.

**Complemento de pago** — `data.complementoPago` (null si el CFDI no lo trae):

| Campo | Contenido |
|---|---|
| `version` | `2.0` o `1.0` |
| `totales` | Todos los atributos de `pago20:Totales` en camelCase: `montoTotalPagos`, `totalTrasladosBaseIVA16`, `totalTrasladosImpuestoIVA16`, `totalRetencionesISR`… |
| `montoTotalConLetra` | Monto total de pagos con letra (pesos) |
| `pagos[]` | `numero`, `fechaPago`, `formaDePagoP`, `formaDePagoPDesc`, `monedaP`, `tipoCambioP`, `monto`, `montoConLetra`, `numOperacion`, cuentas ordenante y beneficiaria, `documentos` (cuántos) |
| `documentos[]` | **Todos** los documentos relacionados, aplanados: `numPago`, `fechaPago`, `idDocumento`, `serie`, `folio`, `monedaDR`, `equivalenciaDR`, `numParcialidad`, `impSaldoAnt`, `impPagado`, `impSaldoInsoluto`, `objetoImpDR` |

**Nómina** — `data.nomina` (null si el CFDI no la trae):

| Campo | Contenido |
|---|---|
| Datos del pago | `tipoNomina`, `tipoNominaDesc`, `fechaPago`, `fechaInicialPago`, `fechaFinalPago`, `numDiasPagados`, `totalPercepciones`, `totalDeducciones`, `totalOtrosPagos` |
| `netoAPagar` | Percepciones + otros pagos − deducciones |
| `emisor` | `curp`, `registroPatronal`, `rfcPatronOrigen` |
| `receptor` | `curp`, `numSeguridadSocial`, `fechaInicioRelLaboral`, `antiguedad`, `tipoContrato(Desc)`, `sindicalizado`, `tipoJornada(Desc)`, `tipoRegimen(Desc)`, `numEmpleado`, `departamento`, `puesto`, `riesgoPuesto`, `periodicidadPago(Desc)`, `banco`, `cuentaBancaria`, `salarioBaseCotApor`, `salarioDiarioIntegrado`, `claveEntFed` |
| `totales` | `totalSueldos`, `totalGravado`, `totalExento`, `totalSeparacionIndemnizacion`, `totalJubilacionPensionRetiro`, `totalOtrasDeducciones`, `totalImpuestosRetenidos` |
| `percepciones[]` | `tipoPercepcion`, `clave`, `concepto`, `importeGravado`, `importeExento`, `importe` (suma) |
| `deducciones[]` | `tipoDeduccion`, `clave`, `concepto`, `importe` |
| `otrosPagos[]` | `tipoOtroPago`, `clave`, `concepto`, `importe`, `subsidioCausado`. La plantilla muestra el subsidio causado junto al concepto, porque el subsidio suele pagarse en $0 |
| `incapacidades[]` | `diasIncapacidad`, `tipoIncapacidad`, `importeMonetario` |

Catálogos nuevos: `c_TipoRelacion`, `c_TipoNomina`, `c_PeriodicidadPago`, `c_TipoContrato`, `c_TipoJornada` y `c_TipoRegimen`.

### XML adjunto al PDF

| Variante | Cómo |
|---|---|
| JSON | `POST /api/cfdi/render` con `{ "xml": "…", "attachXml": true }` |
| XML directo | `POST /api/cfdi/render?attachXml=true` con `Content-Type: application/xml` |

- El adjunto se llama `{UUID}.xml` y se marca como representación alternativa del documento (`AFRelationship /Alternative`, como en Factur-X).
- Los visores de PDF lo muestran en el panel de adjuntos.
- Por defecto **no** se adjunta, así que el PDF sale igual que antes.

### Formatos con fondo

En la página de la plantilla:

```jsonc
"page": {
  "size": "letter",
  "background": "https://…/formato.png",      // imagen PNG o JPG
  "backgroundPdf": "data:application/pdf;base64,…"  // o un PDF
}
```

| | `background` (imagen) | `backgroundPdf` (PDF) |
|---|---|---|
| Formato | PNG o JPG | PDF |
| Dónde se ve | PDF, vista previa PNG y lienzo del editor | Solo en el PDF generado |
| Tamaño | Se estira a la página completa (también los márgenes) | Cada página del documento usa la página del mismo número; si el documento tiene más, se repite la última |
| Origen | URL http(s), data URI o base64, hasta 5 MB. Admite expresiones (`{{data.fondo}}`) | Igual |
| Si no carga | 400 con el motivo | 400 con el motivo |

- Los elementos se colocan encima con las coordenadas de siempre.
- En el editor, con fondo las bandas se dibujan **pegadas**, como en la primera página real, para alinear sobre el formato. "Subir archivo" guarda el fondo dentro de la plantilla, como data URI.
- Se verificó la alineación: en una prueba con el mismo formato como imagen y como PDF, los datos quedaron en la misma línea base que las etiquetas del formato.

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| — | `TemplateEngine/Cfdi/CfdiComplementos.cs` (Pagos y Nómina); los ayudantes de `CfdiXmlConverter` (`Child`, `Attr`, `Str`, `Num`…) pasan a `internal` |
| `PageDefinition` | Nuevas `Background` y `BackgroundPdf`; `RenderDocument` lleva `BackgroundImage` y `BackgroundPdf` |
| `PdfProcessingOptions(Watermark, Protection)` | Además `Attachments` (`PdfAttachment`) y `Background` (PDF). Orden: fondo, marca de agua, adjuntos, cifrado |
| `QuestPdfRenderer(imageLoader)` | `QuestPdfRenderer(imageLoader, IPdfOperations? pdf = null)`; aplica el PDF de fondo después de generar |
| `CfdiController` siempre usaba `cfdi-factura` | `CfdiController.TemplateFor(tipo)` y opción `attachXml` |
| Pruebas: solo la factura en `TestData` | Todos los `samples/cfdi/*.xml` y `Templates/*.json` |
| — | La prueba `Signed_Url_Validates_Only_Untampered` fallaba 1 de cada 64 veces (ver la bitácora); corregida |

---

## 0.7.0 — 2026-11-28 — Fase 5: editor visual y dashboard

### Resumen

- **Editor visual** en `/editor/` (React + TypeScript), servido por la misma API.
  - Lienzo con las bandas de la plantilla (encabezado, secciones, pie).
  - Componentes que se arrastran desde una paleta, se mueven y se redimensionan con el ratón.
  - Panel de propiedades, árbol de campos sacado de los datos de prueba, deshacer/rehacer y zoom.
- **Vista previa en vivo** con el motor real: `POST /api/v1/preview` genera la plantilla que se está editando, sin guardarla.
- **Dashboard:** plantillas (crear, editar, archivar, obtener el código para incrustar) y API keys (crear, regenerar, revocar).
- **Editor embebible:** una app crea una **sesión limitada a una plantilla** y la muestra en un iframe. Esa sesión solo puede editar esa plantilla.
- **Sesiones del editor** (`dse_…`): la API key se cambia por un token de corta duración, y la key nunca llega al navegador.
- La plantilla incluida `cfdi-factura` ahora trae **datos de prueba** (el CFDI de ejemplo). Las plantillas creadas con `from-builtin` los copian.

### Cómo se usa

**Dashboard (personas):** abrir `https://{api}/editor/` y escribir una API key del workspace. Se cambia por una sesión de 8 horas y no se guarda.

**Incrustado en otra app:**

1. El **servidor** de la app pide una sesión con su API key, justo antes de mostrar el editor:
   ```
   POST /api/v1/editor-sessions
   X-API-Key: dsk_…
   { "templateId": "…", "expiresInMinutes": 60 }
   ```
   Respuesta: `{ token, scope: "template", templateId, expiresAt, editorUrl }`.
2. El navegador abre `editorUrl` en un iframe. El token va en el fragmento (`#token=…`): no viaja al servidor ni aparece en logs o en el `Referer`.
3. Al guardar, el editor avisa a la página anfitriona:
   ```js
   window.addEventListener('message', (e) => {
     if (e.data?.type === 'documentstudio:saved') { /* e.data.templateId, e.data.version */ }
   });
   ```
4. Si la app está en otro dominio, ese origen se agrega a `Editor:AllowedFrameAncestors`. Sin eso, el navegador bloquea el iframe.

### Endpoints nuevos

| Método y ruta | Qué hace |
|---|---|
| `POST /api/v1/editor-sessions` | `{ templateId?, expiresInMinutes? }` → 201 con el token y `editorUrl`. Sin `templateId`: sesión de workspace. Por defecto 60 min, máximo 480 |
| `GET /api/v1/editor/session` | Credencial actual: `kind` (`apiKey`, `workspace` o `template`), `templateId`, `expiresAt`, workspace |
| `POST /api/v1/preview` | `{ definition, data?, format?, page?, dpi? }`. `png` (por defecto) devuelve una página con `X-Total-Pages`; `pdf` el documento completo. Los errores de plantilla o de expresión responden 400 |
| `GET /editor/…` | El editor; no necesita key (se autentica después con el token) |

### Qué puede hacer cada credencial

| | API key | Sesión de workspace | Sesión de plantilla |
|---|---|---|---|
| Todo lo del workspace (plantillas, documentos, keys) | ✔ | ✔ | ✘ |
| Leer, guardar y restaurar **su** plantilla y ver sus versiones | ✔ | ✔ | ✔ |
| Vista previa (`/api/v1/preview`) | ✔ | ✔ | ✔ |
| Publicar, archivar o generar documentos | ✔ | ✔ | ✘ (403) |
| Crear sesión de workspace | ✔ | ✘ (403) | ✘ |
| Crear sesión de plantilla | ✔ | ✔ (no dura más que la propia) | ✘ |

- Las sesiones se envían como `Authorization: Bearer dse_…`.
- **Revocar o regenerar la API key** que creó una sesión, o **suspender** el workspace, la invalida en la siguiente petición.
- Una sesión de workspace no puede crear otra de workspace: así una sesión robada no se puede alargar indefinidamente.

### Configuración nueva

| Clave | Por defecto | Para qué |
|---|---|---|
| `Editor:SigningKey` | — | Clave para firmar las sesiones (mínimo 32 caracteres). **Obligatoria en servidores:** sin ella se genera una al arrancar y las sesiones abiertas se pierden al reiniciar. Variable `Editor__SigningKey` |
| `Editor:DefaultSessionMinutes` / `MaxSessionMinutes` | 60 / 480 | |
| `Editor:AllowedFrameAncestors` | `[]` | Orígenes que pueden incrustar el editor, por ejemplo `["https://app.cliente.com"]`. Vacío = solo el mismo origen |

En desarrollo: `dotnet user-secrets set "Editor:SigningKey" "<48+ caracteres>" --project src/ACCloud.DocumentStudio.Api`.

**Sin migración de base de datos:** las sesiones no se guardan, vencen solas.

### Compilar y publicar

- El editor está en `src/ACCloud.DocumentStudio.Editor` (ver su `README.md`).
- **Desarrollo:** `npm install` y `npm run build`, que compila en `src/ACCloud.DocumentStudio.Api/wwwroot/editor` (ignorado por git). Para trabajar en el editor: `npm run dev`.
- **Publicar:** `dotnet publish` de la API ejecuta `npm ci` y `npm run build`, así que el servidor de compilación **necesita Node 20 o superior**. Sin Node: `-p:SkipEditorBuild=true`, con el editor ya compilado.
- Sin compilar, `/editor/` responde 404 con instrucciones; el resto de la API funciona igual.
- Versiones fijadas: React 19.3.1, Vite 8.3.8, TypeScript 6.0.3.

### Seguridad del editor

- Las páginas de `/editor` llevan:
  - **CSP:** `script-src 'self'`, `connect-src 'self'` y `frame-ancestors` según la configuración;
  - `Referrer-Policy: no-referrer` y `X-Content-Type-Options: nosniff`.
- El token vive en `sessionStorage`: se borra al cerrar la pestaña y no se comparte con otras.

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| `IApiKeyAuthenticator` solo aceptaba `dsk_…` | También `dse_…`. `ApiKeyIdentity` lleva `Kind` (`CredentialKind`), `TemplateId` y `ExpiresAt` |
| — | `Application/Accounts/EditorSessions.cs`: `EditorSessionTokens` (HMAC), `EditorSessionService` y `EditorOptions` |
| — | `IApiKeyRepository.FindByIdAsync` (sin filtro de workspace; se usa al validar sesiones) |
| Política por defecto: key válida y workspace activo | Además, `TemplateSessionScopeRequirement`, que restringe las sesiones de plantilla |
| — | `Api/Services/EditorHosting.cs`: archivos estáticos, rutas del editor y cabeceras de seguridad |
| `BuiltInTemplateProvider` solo plantillas | También `GetSampleData(nombre)` desde `Templates/SampleData/` |
| — | La API expone sus internos a las pruebas (`InternalsVisibleTo`) |

---

## 0.6.0 — 2026-11-27 — Fase 4: workspaces y API keys

### Resumen

- **Toda la API exige API key** (`X-API-Key: dsk_…` o `Authorization: Bearer dsk_…`), salvo Swagger y la descarga por URL firmada.
- **Workspaces (multi-tenant):** plantillas, trabajos y keys pertenecen a un workspace. Un workspace **no puede ver ni usar** nada de otro: responde 404, como si no existiera.
- **API keys** con hash; cada workspace crea, revoca y regenera las suyas.
- **Administración** con una clave aparte: crear workspaces, suspenderlos y emitir keys.
- **Uso ilimitado:** no hay créditos, cuotas, planes ni límite de peticiones para quien usa una key válida.

### ⚠️ Cambio que rompe compatibilidad: todas las rutas exigen API key

| Antes (0.5) | Ahora (0.6) |
|---|---|
| `/api/render`, `/api/cfdi/*`, `/api/templates/builtin` y `/api/v1/*` funcionaban sin credenciales | Responden **401** sin una key válida |
| — | `/api/v1/files/{id}` (URL firmada) y `/swagger` siguen abiertos |

**Qué hacer** (por ejemplo, si CFDI Manager llama a `/api/cfdi/render`):

1. El administrador crea el workspace del cliente: `POST /api/admin/workspaces`. La respuesta trae la key **una sola vez**.
2. El cliente manda esa key en cada petición, en el header `X-API-Key`.
3. Las plantillas creadas antes de 0.6.0 quedaron en el workspace **"Predeterminado"** (id `00000000-0000-0000-0000-000000000001`). Para seguir usándolas, emite una key para ese workspace: `POST /api/admin/workspaces/00000000-0000-0000-0000-000000000001/api-keys`.

### Endpoints nuevos

**Del workspace** (con su API key):

| Método y ruta | Qué hace |
|---|---|
| `GET /api/v1/account` | Workspace de la key: `id`, `name`, `status` |
| `GET /api/v1/api-keys` | Keys del workspace. Solo muestran el inicio (`dsk_xxxxxxxxxxxx_…`) |
| `POST /api/v1/api-keys` | Crea una key `{ name }` → 201. **La key completa solo aparece aquí** |
| `DELETE /api/v1/api-keys/{id}` | Revoca de inmediato (204). No se puede revocar la única activa (409) |
| `POST /api/v1/api-keys/{id}/regenerate` | Revoca la key y crea otra con el mismo nombre |

**De administración** (header `X-Admin-Key` con el valor de `Admin:ApiKey`):

| Método y ruta | Qué hace |
|---|---|
| `POST /api/admin/workspaces` | `{ name, apiKeyName? }` → 201 con el workspace y su primera key |
| `GET /api/admin/workspaces?page=&pageSize=` | Lista |
| `GET /api/admin/workspaces/{id}` | Detalle |
| `PUT /api/admin/workspaces/{id}` | `{ name?, status? }`; `status` es `Active` o `Suspended` |
| `GET /api/admin/workspaces/{id}/api-keys` | Keys del workspace |
| `POST /api/admin/workspaces/{id}/api-keys` | Emite una key, por ejemplo si el workspace perdió las suyas |

Sin `Admin:ApiKey` configurada (mínimo 32 caracteres), `/api/admin` responde 401 y la administración queda deshabilitada.

### Códigos de respuesta nuevos

| Código | Cuándo |
|---|---|
| 401 | Falta la key, no tiene formato válido, no existe o fue revocada. Incluye `WWW-Authenticate` |
| 403 | El workspace está suspendido |
| 429 | Solo para peticiones **sin** key válida: más de `RateLimiting:AnonymousPerMinute` (120) por minuto desde una IP. Frena intentos de adivinar keys; con key válida no hay límite |

### Seguridad de las keys

- Formato `dsk_` + 12 caracteres de prefijo + `_` + 43 caracteres de secreto (256 bits aleatorios).
- En la base solo se guarda el **SHA-256** de la key. Si se pierde, no se puede recuperar: hay que regenerarla.
- `lastUsedAt` se actualiza como máximo cada 5 minutos.
- Se pueden tener hasta 20 keys activas por workspace.

### Retención

- Los **trabajos asíncronos terminados** se borran después de `Jobs:RetentionDays` (30 por defecto; 0 = conservarlos siempre). La limpieza corre cada hora.
- Los **archivos** se siguen borrando al vencer su URL (máximo `Storage:MaxExpirationMinutes`, 7 días).

### Configuración nueva

| Clave | Para qué |
|---|---|
| `Admin:ApiKey` | Clave de administración. **En servidores:** variable `Admin__ApiKey` |
| `Jobs:RetentionDays` | Días que se conservan los trabajos terminados |
| `RateLimiting:AnonymousPerMinute` | Límite por IP sin key |

En desarrollo:

```
dotnet user-secrets set "Admin:ApiKey" "<48+ caracteres aleatorios>" --project src/ACCloud.DocumentStudio.Api
```

**Base de datos:** migración `AddWorkspacesAndApiKeys`. Crea `workspaces` y `api_keys`, agrega `workspace_id` a `templates` y `document_jobs` (y `api_key_id` a `document_jobs`), y pasa los datos existentes al workspace "Predeterminado".

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| — | Entidades `Workspace` y `ApiKey`; interfaz `IWorkspaceContext` |
| `Template.Create(name, …)` / `DocumentJob.Create(kind, …)` | Reciben primero el `workspaceId` (y en los trabajos, el `apiKeyId`) |
| Consultas sin filtro | **Filtro global de EF** en plantillas, versiones y trabajos, según el workspace del contexto. Sin workspace (administración y tareas internas) no se filtra |
| `DocumentStudioDbContext(options)` | Además, `(options, IWorkspaceContext)`, que es el que usa la inyección de dependencias. El de un parámetro sigue para migraciones y pruebas |
| `DocumentJobWorkItem(jobId, request, baseUrl)` | Lleva también `WorkspaceId` y `ApiKeyId`; el worker los fija en el contexto antes de procesar |
| — | `Api/Security`: manejadores `ApiKey` y `AdminKey`, política de respaldo, límite por IP sin key |
| — | `Infrastructure/Accounts/RetentionCleanupService` e `IDocumentJobRepository.DeleteFinishedBeforeAsync` |
| Pruebas de la API en memoria sin credenciales | Usan `FixedKeyAuthenticator` (siguen sin necesitar base) |

---

## 0.5.0 — 2026-11-27 — Fase 3: entrega por URL, trabajos asíncronos y operaciones PDF

### Resumen

- **Entrega por URL:** con `output: "url"` la API guarda el archivo y responde JSON con una **URL firmada que expira** (60 min por defecto, máximo 7 días). Sin la clave del servidor no se puede crear una URL ni alargar su vigencia.
- **Generación asíncrona:** las rutas `/async` responden **202** de inmediato. El resultado se consulta en `GET /api/v1/jobs/{id}` o llega a un **webhook firmado** con HMAC-SHA256.
- **Unir documentos:** varias plantillas guardadas y PDFs existentes (base64) en un solo PDF, en el orden enviado.
- **PDF con contraseña** (AES-256) y permisos de impresión, copia y edición.
- **Marca de agua** de texto, centrada en cada página, con color, opacidad, tamaño y rotación.
- Contraseña y marca de agua se pueden combinar con cualquier forma de generar, también al unir.
- La salida como imagen ya existía desde 0.4.0 (`format: "png"`).

### Endpoints nuevos y cambiados (v1)

| Método y ruta | Qué hace |
|---|---|
| `POST /api/v1/documents` | **Cambia:** acepta las opciones de entrega de abajo. Sin ellas responde igual que antes |
| `POST /api/v1/documents/merge` | Une documentos. Body: `{ items: [ { templateId, version?, data? } \| { pdf } ], …opciones }` |
| `POST /api/v1/documents/async` | Igual que `/documents`, pero encola y responde 202 con el trabajo y header `Location` |
| `POST /api/v1/documents/merge/async` | Igual que `/merge`, en modo asíncrono |
| `GET /api/v1/jobs/{id}` | Estado: `Queued`, `Running`, `Succeeded` (con `result.url`) o `Failed` (con `error`) |
| `GET /api/v1/files/{id}?expires=&signature=&download=` | Descarga. La API arma esta URL; no hay que construirla a mano |

**Opciones de entrega** (en `/documents`, `/merge` y sus versiones `/async`):

| Campo | Valores | Nota |
|---|---|---|
| `output` | `file` (por defecto) \| `url` | `url` responde `{ url, fileName, contentType, size, expiresAt, totalPages }`. En `/async` siempre es URL |
| `expiration` | minutos, de 1 a 10080 | Por defecto 60 |
| `fileName` | texto | Sin extensión |
| `password` | texto, hasta 128 | Contraseña para abrir. Solo PDF |
| `ownerPassword` | texto | Quita las restricciones. Si se omite se genera una aleatoria que no se devuelve |
| `permissions` | `{ print: true, copy: false, modify: false }` | Solo con `password` |
| `watermark` | `{ text, fontSize: 60, color: "#808080", opacity: 0.15, rotation: -45 }` | Solo `text` es obligatorio. Solo PDF |
| `webhookUrl` | URL http(s) | **Solo en `/async`**; en las rutas síncronas responde 400 |

`items` del merge: de 1 a 20 elementos. Cada uno lleva `templateId` **o** `pdf` (base64, también acepta `data:application/pdf;base64,…`), no ambos. Sin `data` se usan los datos de prueba de la versión.

**Respuestas de la descarga:**

| Código | Cuándo |
|---|---|
| 200 | Archivo. `inline` por defecto; `attachment` con `download=true` |
| 403 | La firma no corresponde (URL alterada o emitida con otra clave) |
| 410 | La URL expiró. Hay que volver a generar |
| 404 | El archivo ya no existe |

### Webhook

Al terminar el trabajo (bien o mal) se hace `POST` al `webhookUrl` con este cuerpo:

```json
{ "event": "document.succeeded", "job": { "id": "…", "status": "Succeeded", "result": { "url": "…", "expiresAt": "…" } } }
```

`event` es `document.succeeded` o `document.failed`. El objeto `job` es el mismo que devuelve `GET /api/v1/jobs/{id}`, sin el bloque `webhook`.

| Header | Contenido |
|---|---|
| `X-DocumentStudio-Event` | El mismo `event` |
| `X-DocumentStudio-Delivery` | Id de la entrega; **se repite en los reintentos**, sirve para descartar duplicados |
| `X-DocumentStudio-Timestamp` | Segundos Unix |
| `X-DocumentStudio-Signature` | `sha256=` + HMAC-SHA256 en hexadecimal de `"{timestamp}.{cuerpo}"` con `Webhooks:SigningKey`. No se envía si no hay clave |

**Cómo verificar en el receptor:** calcular el HMAC del cuerpo crudo (sin volver a serializarlo), compararlo en tiempo constante y rechazar timestamps de más de 5 minutos.

**Entrega:**

- Cualquier respuesta 2xx cuenta como entregado.
- Se reintenta ante 5xx, 408, 429, timeout (10 s) o error de red: 3 intentos, a los 5 y 30 s.
- Las redirecciones y los demás 4xx no se reintentan.
- El resultado queda en `job.webhook` (`status`, `attempts`, `lastError`).

**Seguridad:** fuera de Development el webhook **no** se envía a localhost, redes privadas, link-local (incluye `169.254.169.254`, metadatos de la nube) ni CGNAT. La IP se revisa al conectar, así que un DNS que cambia de respuesta no lo evade. Tampoco se siguen redirecciones.

### Configuración nueva

| Clave | Por defecto | Para qué |
|---|---|---|
| `Storage:LocalPath` | `App_Data/files` | Carpeta de los archivos; relativa a la carpeta de la API. Está en `.gitignore` |
| `Storage:SigningKey` | — | **Obligatoria en servidores** (mínimo 32 caracteres). Si falta, se genera una al arrancar y las URLs dejan de servir al reiniciar |
| `Storage:PublicBaseUrl` | — | URL pública de la API. **Necesaria detrás de un proxy**; si falta se usa la de la petición |
| `Storage:DefaultExpirationMinutes` / `MaxExpirationMinutes` | 60 / 10080 | |
| `Storage:CleanupIntervalMinutes` | 10 | Cada cuánto se borran los archivos vencidos |
| `Jobs:Concurrency` / `Jobs:QueueCapacity` | 2 / 100 | Con la cola llena, `/async` responde **503** |
| `Webhooks:SigningKey` | — | Clave para firmar los webhooks; compartirla con quien los recibe |
| `Webhooks:TimeoutSeconds` / `MaxAttempts` / `RetryDelaysSeconds` | 10 / 3 / [5, 30] | |
| `Webhooks:AllowPrivateNetworks` | `false` (`true` en Development) | **No activar en servidores** |

En desarrollo las dos claves se guardan en user-secrets:

```
dotnet user-secrets set "Storage:SigningKey" "<48+ caracteres aleatorios>" --project src/ACCloud.DocumentStudio.Api
dotnet user-secrets set "Webhooks:SigningKey" "<otra clave>" --project src/ACCloud.DocumentStudio.Api
```

En servidores van en variables de entorno: `Storage__SigningKey` y `Webhooks__SigningKey`.

**Base de datos:** migración nueva `AddDocumentJobs`, que crea la tabla `document_studio.document_jobs`. En Development se aplica sola; en servidores, con `dotnet ef database update`, igual que en 0.4.0.

### Límites de esta versión

- **Una sola instancia.** La cola vive en memoria (Channels) y los archivos en disco local. Con varias instancias hay que cambiar a una cola externa y a S3 o Azure Blob; las interfaces `IDocumentJobQueue` e `IFileStorage` ya están separadas para eso.
- **Si la API se reinicia**, los trabajos en cola o en proceso se marcan `Failed` ("vuelve a enviarlo") y no se reintentan. Los datos del documento nunca se guardan en la base; solo el estado y el resultado.
- **Quien conoce el id de un trabajo puede obtener su URL.** El id es un GUID aleatorio, pero no hay autenticación hasta la Fase 4.

### Cambios internos (código)

| Antes | Ahora |
|---|---|
| — | Proyecto nuevo **`Infrastructure`**: `LocalFileStorage`, `HmacFileUrlSigner`, `ExpiredFileCleanupService`, `ChannelDocumentJobQueue`, `DocumentJobWorker`, `HttpWebhookSender` y `SafeNetworkHandler` |
| — | `Rendering.Abstractions/IPdfOperations` y su implementación `Renderer/Services/QuestPdfOperations`, que usa `DocumentOperation` de QuestPDF (qpdf); **no hace falta otra librería** |
| `DocumentService(repo, generator)` | `DocumentService(repo, generator, pdfOperations)`, con `MergeAsync` y `ValidateAsync` |
| `CreateDocumentRequest.FileName` | Se movió a la clase base `DocumentOutputOptions`; el JSON no cambia |
| Sin cadena de conexión, el DbContext fallaba **al crearse** | Falla **al abrir la conexión**. Los controladores que dependen del DbContext pero no lo usan (p. ej. `/merge` solo con PDFs) funcionan sin base |
| Pruebas de Postgres con `IClassFixture<PostgresFixture>` | `[Collection(PostgresCollection.Name)]`: la base se recrea una vez y las clases no corren en paralelo |
| — | Dependencia de pruebas `PdfPig` 0.1.16, para leer los PDFs generados: páginas, texto y contraseña |

---

## 0.4.0 — 2026-11-26 — Fase 2: plantillas guardadas en PostgreSQL

### Resumen

- Las plantillas se guardan en **PostgreSQL** con **historial de versiones**: cada guardado crea una versión inmutable.
- Una versión puede **publicarse**. Al generar se usa la versión pedida, si no la publicada, y si no la más reciente. Así se puede editar sin afectar lo que ya está en producción.
- **Rollback** sin perder historial: restaurar una versión anterior crea una versión nueva igual a ella.
- Cada versión guarda **datos de prueba** (`sampleData`) para el editor y la vista previa. Si al generar no se envía `data`, se usan esos.
- Las expresiones se **validan al guardar**: una plantilla con sintaxis inválida no se guarda (400).
- **Eliminación lógica:** archivar oculta la plantilla y bloquea su uso, pero conserva el historial.
- `POST /api/cfdi/render` acepta `templateId` + `version` para usar una plantilla guardada.
- Capas desacopladas: TemplateEngine ya no depende de QuestPDF (proyecto nuevo `Rendering.Abstractions`).

### Endpoints nuevos (v1)

| Método y ruta | Qué hace |
|---|---|
| `POST /api/v1/templates` | Crea la plantilla (versión 1). Body: `{ name, description?, definition, sampleData? }` |
| `POST /api/v1/templates/from-builtin` | La crea copiando una incluida. Body: `{ builtIn: "cfdi-factura", name? }` |
| `GET /api/v1/templates?search=&page=&pageSize=&includeArchived=` | Lista paginada (máx. 100 por página), las más recientes primero |
| `GET /api/v1/templates/{id}` | Detalle con la definición y los datos de prueba de la versión más reciente |
| `PUT /api/v1/templates/{id}` | Renombra y/o crea una versión. Body: `{ name?, description?, definition?, sampleData?, comment? }` |
| `DELETE /api/v1/templates/{id}` | Archiva (204) |
| `POST /api/v1/templates/{id}/publish` | Publica `{ version? }` (por defecto la más reciente) |
| `POST /api/v1/templates/{id}/unpublish` | Quita la publicación |
| `GET /api/v1/templates/{id}/versions` | Historial: `version`, `comment`, `createdAt`, `isCurrent`, `isPublished` |
| `GET /api/v1/templates/{id}/versions/{n}` | Definición y datos de prueba de esa versión |
| `POST /api/v1/templates/{id}/versions/{n}/restore` | Crea una versión nueva igual a la `n` |
| `POST /api/v1/documents` | Genera. Body: `{ templateId, version?, data?, format: "pdf"\|"png", page?, dpi?, fileName? }` |

**Reglas de `PUT`:**

- Solo `name`/`description`: renombra sin crear versión.
- Con `definition` o `sampleData`: crea una versión. Si no se envía `sampleData`, se copian los datos de prueba de la versión actual.

**Códigos de respuesta nuevos:**

| Código | Cuándo |
|---|---|
| 404 | La plantilla o versión no existe; también al generar con una plantilla archivada |
| 409 | Dos guardados simultáneos intentaron crear el mismo número de versión. Volver a cargar e intentar de nuevo |
| 503 | La base no está configurada. Los endpoints sin base (`/api/render`, `/api/cfdi/*` con plantilla incluida, `/api/templates/builtin`) siguen funcionando |

Ejemplos listos en [ACCloud.DocumentStudio.Api.http](../src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http), sección "API v1".

### Configuración de la base de datos

La API lee `ConnectionStrings:DocumentStudio`. No hay contraseñas en el repositorio.

- **Desarrollo:** user-secrets del proyecto Api.
  ```
  dotnet user-secrets set "ConnectionStrings:DocumentStudio" "Host=localhost;Port=5432;Database=documentstudio;Username=...;Password=..." --project src/ACCloud.DocumentStudio.Api
  ```
- **Servidor:** variable de entorno `ConnectionStrings__DocumentStudio`.
- **Migraciones:** en Development se aplican solas al arrancar (`Database:MigrateOnStartup: true`); crean la base si no existe. En otros entornos están apagadas. Para aplicarlas a mano:
  ```
  set DOCUMENTSTUDIO_CONNECTION=Host=...;Database=documentstudio;Username=...;Password=...
  dotnet ef database update --project src/ACCloud.DocumentStudio.Persistence
  ```
- **Esquema:** `document_studio`, con las tablas `templates`, `template_versions` y `__ef_migrations_history`. Nombres en snake_case; definiciones y datos de prueba en `jsonb`. Índice único `(template_id, version_number)`.
- **Pruebas contra PostgreSQL:** usan la base `documentstudio_test`, que se recrea en cada ejecución. Toman la cadena de `DOCUMENTSTUDIO_TEST_CONNECTION` o, si no existe, de los user-secrets de la API, cambiando el nombre de la base. Sin configuración se marcan como omitidas.

### ⚠️ Cambios internos (código)

| Antes | Ahora |
|---|---|
| `Renderer.Models.*`, `Renderer.DocumentValidationException`, `Renderer.Interfaces.IDocumentRenderer` | Namespaces `Rendering.Abstractions.Models` y `Rendering.Abstractions` (proyecto nuevo) |
| TemplateEngine → Renderer | TemplateEngine → Rendering.Abstractions; solo la API conoce QuestPDF |
| Entidad `Template` con `IsPublished` y `Publish()` | `Status`, `CurrentVersion`, `PublishedVersion`, `AddVersion`, `Publish(n)`, `Archive`, `ResolveVersion` |
| `ITemplateRepository` (3 métodos) | `GetAsync`, `GetVersionAsync`, `ListVersionsAsync`, `ListAsync`, `Add`, `SaveChangesAsync` |
| `Api/Controllers/TemplatesController` (incluidas) | Renombrado `BuiltInTemplatesController`; la ruta `/api/templates/builtin` no cambia |

### Corrección de un error de 0.3.0

- **Swagger:** `/swagger/v1/swagger.json` respondía **500** desde 0.3.0. `/api/cfdi/data` y `/api/cfdi/render` tienen dos acciones con la misma ruta (JSON y XML), y OpenAPI no lo admite.
- **Arreglo:** las variantes XML siguen funcionando, pero ya no aparecen en Swagger; su descripción quedó en las variantes JSON.
- **Prevención:** una prueba nueva levanta la API en memoria y valida Swagger.

---

## 0.3.0 — 2026-11-25 — Fase 1: motor de secciones y CFDI

### Resumen

- Las plantillas se organizan en **secciones**: `header` (se repite en cada página), `sections[]` (cuerpo) y `footer` (se repite en cada página).
- Una sección con `dataSource` **se repite por cada elemento de un arreglo** (renglones de factura). La paginación es automática.
- Los elementos se dibujan en su **posición real** (`x`, `y`, `width`, `height` en **milímetros**).
- Elementos nuevos: `image`, `line`, `rect`, `qr`, `barcode`.
- Expresiones con contexto `data` / `row` / `sys` y funciones (`ifNull`, `sum`, `formatCurrency`…).
- **CFDI 3.3/4.0:** convertidor XML→JSON, plantilla de factura incluida y endpoints `/api/cfdi/*`.
- Errores de plantilla, datos o XML: **400 ProblemDetails** con mensaje en español (antes, 500 con stack trace).
- `type` ya **no** tiene que ser la primera propiedad de cada elemento.

### ⚠️ Cambios que afectan a clientes existentes

| Antes (0.2) | Ahora (0.3) | Qué hacer |
|---|---|---|
| `x/y/width/height` se ignoraban | Se respetan, en **mm** | Revisar que las medidas estén en mm |
| `fontSize` entero | Decimal, en puntos | Nada (los enteros siguen siendo válidos) |
| Errores devolvían 500 | 400 con `ProblemDetails` | Leer `detail` en lugar del cuerpo en texto |
| `IDocumentRenderer.Render(List<…>)` | `RenderAsync(RenderDocument)` | Solo afecta a código interno |
| `ITemplateCompiler.Compile(t, object)` | `Compile(t, JsonElement)` | Solo afecta a código interno |

`template.elements` (sin sección) **sigue funcionando**: se trata como la primera sección del cuerpo.

### Endpoints

| Método y ruta | Entrada | Salida |
|---|---|---|
| `POST /api/render` | `{ template, data }` | PDF |
| `POST /api/render/preview?page=1&dpi=96` | `{ template, data }` | PNG de la página; header `X-Total-Pages` |
| `POST /api/cfdi/render` | JSON `{ xml, template?, templateName? }` o XML directo (`application/xml`, `?template=`) | PDF, nombrado `{UUID}.pdf` |
| `POST /api/cfdi/data` | JSON `{ xml }` o XML directo | JSON que recibe la plantilla |
| `GET /api/templates/builtin` | — | Nombres de plantillas incluidas |
| `GET /api/templates/builtin/{nombre}` | — | Plantilla en JSON |

Ejemplos listos en [ACCloud.DocumentStudio.Api.http](../src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http).

### Referencia del contrato de plantilla

```jsonc
{
  "page": { "size": "letter", "orientation": "portrait",      // o width/height en mm
            "margin": { "top": 10, "right": 10, "bottom": 10, "left": 10 } },
  "header":   { "height": 30, "elements": [ ... ] },            // cada página
  "sections": [
    { "name": "conceptos", "height": 9, "dataSource": "data.conceptos",
      "visibleIf": "gt(row.cantidad, 0)", "elements": [ ... ] },
    { "name": "totales", "height": 30, "elements": [ ... ] }
  ],
  "footer":   { "height": 6, "elements": [ ... ] }               // cada página
}
```

- `page.size`: `letter` (por defecto), `legal`, `a4`, `a5`. Sin `size` se usan `width`/`height`.
- `section.height`: si es 0 se calcula con el elemento más bajo. Una sección no se parte entre páginas.

**Propiedades comunes de elementos:** `type`, `id`, `x`, `y`, `width`, `height` (mm, relativos a la sección), `zIndex`, `visible`, `visibleIf`.

| `type` | Propiedades propias |
|---|---|
| `text` | `value`, `fontSize` (pt, 10), `bold`, `italic`, `color`, `backgroundColor`, `align` (left/center/right), `verticalAlign` (top/middle/bottom), `fontFamily`, `wrapAnywhere`. Si no cabe en su caja, se reduce. |
| `image` | `source` (URL http(s), data URI o base64; admite expresiones), `fit` (contain/fill/width/height) |
| `line` | `color`, `thickness` (pt). Horizontal si `width ≥ height` |
| `rect` | `borderColor`, `borderWidth` (pt), `fillColor`, `cornerRadius` (mm) |
| `qr` | `value` |
| `barcode` | `value`, `format` (code128, code39, ean13, ean8, upca, pdf417, datamatrix) |

### Expresiones

Van entre `{{ }}` dentro de cualquier texto, `source` o `value`. En `dataSource` y `visibleIf` se escriben con o sin llaves.

| Raíz | Significado |
|---|---|
| `data.x.y` | JSON del documento. `{{x.y}}` (sin `data.`) también funciona, por compatibilidad |
| `row.x` | Elemento actual en una sección con `dataSource` |
| `rowIndex` / `rowNumber` | Posición del renglón (desde 0 / desde 1) |
| `sys.pageNumber` / `sys.totalPages` | Página actual / total (se resuelven al paginar) |
| `sys.date` / `sys.now` | Fecha de generación |

Índices de arreglo: `data.items[0].nombre`. Literales: `"texto"`, `'texto'`, `12.5`, `true`, `false`, `null`.

| Función | Ejemplo |
|---|---|
| `ifNull(a, b)` | `ifNull(data.serie, "-")` |
| `if(cond, a, b)` | `if(gt(data.descuento, 0), "Con descuento", "")` |
| `eq ne gt gte lt lte` | `eq(data.moneda, "MXN")` |
| `and or not` | `and(data.timbre, not(data.cancelado))` |
| `formatCurrency(x)` | `$1,234.50` (es-MX) |
| `formatNumber(x, fmt)` | `formatNumber(row.cantidad, "N2")` |
| `formatDate(x, fmt)` | `formatDate(data.fecha, "dd/MM/yyyy HH:mm")` |
| `sum(arr, campo)` / `count(arr)` | `sum(data.items, "importe")` |
| `upper lower trim concat left right` | `right(data.timbre.selloCFD, 8)` |
| `importeConLetra(x, moneda)` | `CIEN PESOS 00/100 M.N.` |

Un nombre de función desconocido, un número equivocado de argumentos o un error de sintaxis devuelven 400 indicando la posición del error.

### CFDI

`POST /api/cfdi/data` muestra el JSON exacto que recibe la plantilla. Campos principales:

- `data.serie`, `folio`, `fecha`, `subTotal`, `descuento`, `total`, `moneda`, `tipoCambio`
- `formaPago`/`formaPagoDesc`, `metodoPago`/`metodoPagoDesc`, `tipoDeComprobante`/`tipoDeComprobanteDesc`
- `data.emisor` → `rfc`, `nombre`, `regimenFiscal`, `regimenFiscalDesc`
- `data.receptor` → `rfc`, `nombre`, `domicilioFiscalReceptor`, `regimenFiscalReceptor(Desc)`, `usoCFDI(Desc)`
- `data.conceptos[]` → `claveProdServ`, `cantidad`, `claveUnidad`, `unidad`, `descripcion`, `valorUnitario`, `importe`, `descuento`, `objetoImp`, `traslados[]`, `retenciones[]`
- `data.impuestos` → `totalImpuestosTrasladados`, `totalImpuestosRetenidos`, `ivaTrasladado`, `iepsTrasladado`, `isrRetenido`, `ivaRetenido`, `traslados[]`, `retenciones[]`
- `data.timbre` → `uuid`, `fechaTimbrado`, `rfcProvCertif`, `selloCFD`, `selloSAT`, `noCertificadoSAT`
- **Campos calculados:**
  - `data.qrUrl`: URL de verificación del SAT;
  - `data.cadenaOriginalTimbre`;
  - `data.totalConLetra`.

La plantilla incluida es `cfdi-factura`, en tamaño carta. Ejemplo de salida: [samples/cfdi/factura-ejemplo.pdf](../samples/cfdi/factura-ejemplo.pdf).

El convertidor **no valida** sellos, certificados ni el XSD del SAT; solo lee el XML para imprimirlo.

### Archivos

- **Nuevos:**
  - `TemplateEngine/Expressions/*`: parser, evaluador, funciones, importe con letra;
  - `TemplateEngine/Cfdi/*`;
  - `TemplateEngine/Services/PageSizes.cs`;
  - modelos de sección y de elementos;
  - `Renderer/Services/{HttpImageLoader, BarcodeSvgFactory}.cs`;
  - `Renderer/Models/{RenderDocument, RenderBand, …}`;
  - `Api/Controllers/{CfdiController, TemplatesController}.cs`;
  - `Api/Services/*`;
  - `Api/Templates/cfdi-factura.json`;
  - `samples/cfdi/*`.
- **Eliminados:**
  - `Renderer/Models/RenderPage.cs` y `Renderer/Layout/*`: reemplazados por `RenderDocument`/`RenderBand`;
  - `TemplateEngine/Models/Enums/ElementType.cs`: sin uso.
- **Dependencia nueva:** `ZXing.Net` 0.16.11 (QR y códigos de barras como SVG).

---

## 0.2.0 — 2026-11-25

### ⚠️ Cambio que rompe compatibilidad: los elementos requieren `type`

`POST /api/render` ahora exige que cada objeto de `template.elements` traiga un campo `type`.
Antes, **cualquier** petición con elementos fallaba con 500, así que no hay clientes funcionando que romper. Aun así, el contrato cambió.

**Antes (fallaba siempre):**

```json
{ "value": "Hola {{nombre}}", "fontSize": 14 }
```

**Ahora:**

```json
{ "type": "text", "value": "Hola {{nombre}}", "fontSize": 14 }
```

Reglas:

| Regla | Detalle |
|---|---|
| Valores válidos de `type` | `"text"` (único por ahora) |
| Posición | `type` debe ser la **primera propiedad** del objeto |
| Sin `type` o con valor desconocido | La API responde error (hoy 500, ver pendientes) |

Ejemplo completo:

```http
POST /api/render
Content-Type: application/json

{
  "template": {
    "page": { "width": 600, "height": 800 },
    "elements": [
      { "type": "text", "value": "Hola {{cliente.nombre}}", "fontSize": 14 }
    ]
  },
  "data": { "cliente": { "nombre": "Mundo" } }
}
```

Respuesta: `200 OK`, `application/pdf`, archivo `document.pdf`.

### Cómo agregar un nuevo tipo de elemento

1. Crear la clase en `TemplateEngine/Models/`, heredando de `ElementDefinition`.
2. Registrarla en `ElementDefinition.cs`:
   ```csharp
   [JsonDerivedType(typeof(ImageElementDefinition), "image")]
   ```
3. Manejarla en `TemplateCompiler.Compile` y en `QuestPdfRenderer`.
4. Agregar un caso en `TemplateDefinitionJsonTests`.

### Reorganización de carpetas (sin cambios de namespace)

Los archivos del Renderer se movieron para que la carpeta coincida con el namespace que ya declaraban.
**No cambió ningún `namespace` ni `using`**, así que el código que los consume no necesita ajustes.

| Antes | Ahora |
|---|---|
| `Renderer/Render/Interfaces/IDocumentRenderer.cs` | `Renderer/Interfaces/IDocumentRenderer.cs` |
| `Renderer/Render/Layout/ILayoutEngine.cs` | `Renderer/Layout/ILayoutEngine.cs` |
| `Renderer/Render/Models/SimpleLayoutEngine.cs` | `Renderer/Layout/SimpleLayoutEngine.cs` |
| `Renderer/Render/Services/QuestPdfRenderer.cs` | `Renderer/Services/QuestPdfRenderer.cs` |
| `Api/primer-documento.pdf` | `samples/primer-documento.pdf` |

Archivos eliminados (estaban vacíos o eran plantillas de Visual Studio):

- `Renderer/Render/Interfaces/SimpleLayoutEngine.cs` (vacío, duplicaba el nombre del real)
- `TemplateEngine/Services/TestCompiler.cs` (vacío)
- `Class1.cs` en Application, Contracts, Domain, Persistence, Renderer y TemplateEngine
- `tests/.../UnitTest1.cs` (test vacío)
- Carpeta `ACCloud PDF Builder/` (vacía)

### Solución (`.slnx`)

`ACCloud.DocumentStudio.slnx` solo incluía el proyecto de tests. Ahora incluye los 7 proyectos de `src/`, así que `dotnet build ACCloud.DocumentStudio.slnx` compila todo y Visual Studio los muestra.

### Estructura actual

```
ACCloud DocumentStudio/
├── ACCloud.DocumentStudio.slnx
├── docs/            ← esta guía y la bitácora
├── samples/         ← PDFs de ejemplo
├── src/
│   ├── ACCloud.DocumentStudio.Api/            Controllers, Program.cs
│   ├── ACCloud.DocumentStudio.Application/    (vacío, reservado)
│   ├── ACCloud.DocumentStudio.Contracts/      Render/RenderRequest.cs
│   ├── ACCloud.DocumentStudio.Domain/         Entities, Enums, Interfaces
│   ├── ACCloud.DocumentStudio.Persistence/    (vacío, reservado)
│   ├── ACCloud.DocumentStudio.Renderer/       Interfaces, Layout, Models, Services
│   └── ACCloud.DocumentStudio.TemplateEngine/ Interfaces, Models, Services
└── tests/
    └── ACCloud.DocumentStudio.UnitTests/
```

---

## Pendientes conocidos

Actualizado en 0.9.0. Ya resueltos: posicionamiento real, errores 400, código muerto del layout, `type` en cualquier posición, acoplamiento TemplateEngine→Renderer, plantillas guardadas, **autenticación** (pendiente 1, en 0.6.0), **dashboard** (pendiente 12, en 0.7.0), y **SSRF de imágenes y fondos, cola y archivos para varias instancias, y trabajos interrumpidos** (pendientes 3, 7, 8, 10 y 18, en 0.9.0).

**Nuevos en 0.10.0:**

| # | Tema | Impacto |
|---|---|---|
| 25 | No hay elementos girados, recortes de imagen ni degradados | Lo que trae un diseño de Canva con eso se aproxima (ver `warnings`) |
| 26 | Las fuentes de Canva no están instaladas en el servidor | Se dibujan con la fuente predeterminada. Para respetarlas habría que instalar o registrar los archivos de fuente |
| 27 | Las imágenes importadas quedan como data URI dentro de la versión de la plantilla | Igual que el pendiente 20: las versiones con fotos pesan más en la base |
| 28 | La importación por enlace público depende de la página de Canva (no es una API oficial) | Si Canva cambia su formato deja de funcionar hasta adaptar `CanvaLinkImporter`. La vía `.pptx` no se ve afectada. Alternativa oficial futura: Canva Connect API (OAuth) |
| 29 | Las fuentes de Canva (p. ej. Atteron, Gistesy) tienen licencia de uso dentro de Canva | No se descargan ni se registran en el servidor aunque la página trae sus archivos. Si una fuente es libre (p. ej. Montserrat, OFL), se puede instalar en Windows y QuestPDF la usa |

**Nuevos en 0.9.0:**

| # | Tema | Impacto |
|---|---|---|
| 23 | Los archivos generados se guardan dentro de PostgreSQL | Con mucho volumen la base crece; se borran al vencer (`Storage:CleanupIntervalMinutes`). Si hace falta, implementar `IFileStorage` con S3 o Azure Blob |
| 24 | La actividad del dashboard solo muestra trabajos asíncronos | Las generaciones directas (`POST /api/v1/documents`) no se registran |

**Nuevos en 0.8.0:**

| # | Tema | Impacto |
|---|---|---|
| 18 | ~~Los fondos por URL se descargan desde el servidor, igual que las imágenes~~ | **Resuelto en 0.9.0** con `SafeNetworkHandler` |
| 19 | El PDF de fondo no se ve en el lienzo ni en la vista previa PNG | Se ve con "Abrir PDF". Si hace falta verlo al diseñar, usar el formato como imagen o convertir el PDF a PNG |
| 20 | Un fondo subido se guarda dentro de cada versión de la plantilla (hasta 5 MB) | Las versiones de plantillas con fondo pesan más en la base |
| 21 | Las plantillas de pago y nómina no muestran todos los nodos opcionales (impuestos por documento relacionado, horas extra, incapacidades, subcontratación) | Los datos sí están en `data.complementoPago` y `data.nomina`; se pueden agregar en una copia de la plantilla con el editor |
| 22 | ~~Validar las plantillas con CFDI reales~~ | **Resuelto:** los cinco tipos (ingreso, egreso, pago, nómina y traslado) se probaron con CFDI reales timbrados |

**Nuevos en 0.7.0:**

| # | Tema | Impacto |
|---|---|---|
| 13 | El lienzo es aproximado: muestra las expresiones sin evaluar y los QR o códigos de barras como recuadros | El resultado exacto está en la pestaña Vista previa, que usa el motor real |
| 14 | No hay alineación automática ni guías entre elementos, ni selección múltiple | Se alinea con el ajuste a 1 mm, las flechas y los campos X/Y |
| 15 | Los tipos de `types.ts` se mantienen a mano | Un cambio en los modelos de C# hay que reflejarlo también en el editor (ver su README) |
| 16 | `postMessage` del editor embebido se envía a cualquier origen (`*`) | Solo lleva el id de la plantilla y el número de versión; nunca el token ni el contenido |
| 17 | Cada cambio en un campo de texto crea un paso de deshacer | Escribir una palabra son varios pasos de Ctrl+Z |

**Nuevos en 0.6.0:**

| # | Tema | Impacto |
|---|---|---|
| 11 | El límite por IP (peticiones sin key) vive en memoria | Con varias instancias, cada una cuenta por separado |
| 12 | ~~Sin dashboard~~ | **Resuelto en 0.7.0** (dashboard en /editor/). Siguen sin existir usuarios con contraseña: se entra con una API key |

**Nuevos en 0.5.0:**

| # | Tema | Impacto |
|---|---|---|
| 7 | ~~Cola en memoria y archivos en disco local~~ | **Resuelto en 0.9.0:** cola y archivos en PostgreSQL |
| 8 | ~~Los trabajos interrumpidos por un reinicio se marcan `Failed`~~ | **Resuelto en 0.9.0:** se retoman hasta `Jobs:MaxAttempts` veces |
| 9 | El webhook se entrega en el mismo worker, con reintentos de hasta ~35 s | Un receptor lento ocupa un worker mientras tanto; subir `Jobs:Concurrency` si hace falta |
| 10 | ~~`SafeNetworkHandler` solo protege los webhooks~~ | **Resuelto en 0.9.0:** también imágenes y fondos (`Images:AllowPrivateNetworks`) |

**Pendientes anteriores:**

| # | Tema | Impacto |
|---|---|---|
| 1 | ~~La API no tiene autenticación.~~ | **Resuelto en 0.6.0.** |
| 2 | En desarrollo la API se conecta con el superusuario `postgres`. | Para servidores, crear un usuario dedicado con permisos solo sobre la base `documentstudio`. |
| 3 | ~~Las imágenes por URL se descargan desde el servidor sin filtro.~~ | **Resuelto en 0.9.0:** se rechazan IPs internas salvo con `Images:AllowPrivateNetworks`. |
| 4 | Una sección no se parte entre páginas; una sección más alta que la página provoca error. | Diseñar secciones de altura menor a la página. |
| 5 | Si un texto no cabe en su caja se **reduce** de tamaño en lugar de crecer la sección. | Descripciones muy largas se ven pequeñas; "altura automática" queda pendiente. |
| 6 | El QR usa el `Total` tal como viene en el XML y codifica `fe` en la URL. | Verificar contra el validador del SAT con un CFDI real. |
