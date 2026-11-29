# Bitácora del sistema — ACCloud DocumentStudio

Registro cronológico de diagnósticos, cambios y verificaciones. Lo más reciente va arriba.
Para el resumen orientado a consumidores de la API, ver [GUIA-DE-CAMBIOS.md](GUIA-DE-CAMBIOS.md).

Formato de cada entrada: **Contexto → Diagnóstico → Acción → Verificación → Pendiente**.

---

## 2026-11-29 — Asistente de IA: evaluado y puesto en pausa

**Contexto.** El usuario preguntó si la app podía tener su propia IA.

**Diagnóstico.** Entrenar un modelo propio no conviene por costo, tiempo y calidad. Lo viable es integrar Claude por API desde el backend .NET, con el SDK oficial de C#.

**Acción.** Se propusieron cinco funciones; la primera recomendada es crear una plantilla desde una descripción. El usuario decidió dejarlo en pausa. Se documentó en la hoja de ruta, en "En pausa — Asistente de IA". No se tocó el código.

**Pendiente.** Retomarlo cuando el usuario lo indique.

---

## 2026-11-29 — Manuales actualizados

**Contexto.** El usuario pidió actualizar los manuales.

**Diagnóstico.**

- El `README.md` de la raíz solo tenía el título.
- El README del editor describía el dashboard de la Fase 5: sin Inicio, sin la Plantillas nueva, sin galería, plantillas de imagen ni Canva.
- `Api.http` no tenía ejemplos de `GET /api/v1/jobs` ni de las funciones de la 0.10.0.

**Acción.**

- **`README.md`:** manual completo con:
  - Qué incluye y proyectos de la solución.
  - Desarrollo local (user-secrets, puertos, editor) y publicación como servicio de Windows (`deploy/`, incluido el error de DLL en uso).
  - Claves de administrador y de workspace, y cómo crear el primer workspace.
  - Uso del dashboard y del editor.
  - Modelo de plantillas (documento e imagen, expresiones, fuentes) y las dos vías de Canva.
  - Endpoints principales, CFDI, configuración, pruebas y mapa de la documentación.
- **`src/ACCloud.DocumentStudio.Editor/README.md`:** pantallas, plantillas de imagen, galería con miniaturas, modales de Canva, exportar e importar .json, y la tabla de archivos con `Home.tsx`, `Templates.tsx` y `shared.tsx`.
- **`Api.http`:** `GET /api/v1/jobs` y una sección 0.10.0 con:
  - Catálogo y datos de prueba.
  - Plantilla de imagen: PNG, `dpi: 192` y PDF.
  - Importación `.pptx` (multipart) y por enlace de Canva, con un enlace de ejemplo, no el real.

**Verificación.** Los datos se confirmaron contra el código: firma HMAC-SHA256 del webhook, fuente predeterminada Lato, rutas de los controllers, claves de `appsettings.json` y variable `DOCUMENTSTUDIO_TEST_CONNECTION` de las pruebas. Sin cambios de código.

**Nombre en los ejemplos.** `Api.http` traía desde la Fase 6 el nombre "INGRID XODAR JIMENEZ" en el ejemplo "Formato oficial: PDF de fondo". No es una persona real: con el RFC `XOJI740919U48` es uno de los contribuyentes ficticios que el SAT publica para pruebas de CFDI 4.0, igual que `EKU9003173C9` (Escuela Kemper Urgate) y `URE180429TM6` (Universidad Robotica Española). A petición del usuario se cambió en `Api.http` por un nombre ficticio. Se conserva en `samples/cfdi/nomina-ejemplo.xml` y en los datos de prueba de `cfdi-nomina`, porque son datos oficiales de prueba y cambiarlos alteraría el CFDI timbrado.

---

## 2026-11-28 — Plantillas de imagen e importación desde Canva (0.10.0)

**Contexto.** El usuario pidió dos funciones que la referencia (CraftMyPDF) tiene y DocumentStudio no: "Importar de Canva" y "Plantilla de imagen", con una galería de diseños base.

**Decisiones del usuario.**

- **Canva por archivo .pptx.** Canva no tiene una API oficial que lea un diseño desde su enlace público: la referencia probablemente lee la página por una vía no oficial. La Connect API de Canva exporta a PDF, PNG o PPTX, pero requiere OAuth y registrar una app. Se eligió el PPTX que Canva descarga sin cuenta de desarrollador, con textos y posiciones editables.
- **Galería de imagen:** redes sociales (post e historia), banner de evento, certificado y tarjeta de regalo.
- **Después, también el enlace público (no oficial), como en CraftMyPDF**, en una tarjeta aparte y conservando la vía .pptx. El usuario lo decidió después de conocer el riesgo.

**Análisis del enlace público de Canva.**

- El usuario compartió un diseño de prueba ("Escanea"). La página `canva.com/design/{id}/{código}/view` responde sin sesión. Su script incluye `window['bootstrap'] = JSON.parse('…')` con:
  - `page.Pm.E.draft.content`: el documento en formato compacto, contenido versión 4 y esquema "B".
  - La lista de imágenes (`type: RASTER`), con archivos en varios tamaños.
  - Las fuentes, con su nombre y archivos.
  - La vista previa de la página.
- Las claves se dedujeron comparando contra la vista previa oficial:
  - Elementos: `A` = arriba y `B` = izquierda (no al revés: con esa lectura todos los textos quedan centrados en 396.8 px, la mitad de un A4), `D` = ancho y `C` = alto en px a 96 dpi, `E` = rotación, `F` = transparencia.
  - Tipos: `I` imagen (con recorte en `a.B.B`), `K` texto (rich text con estilos `C` fuente, `G` tamaño, `M` color, `c` alineación, `0` mayúsculas, `I` peso) y `J` forma (trazo SVG, relleno y contorno).
  - Página: tamaño en cm (unidad `A`) y fondo con color e imagen.
- Los datos de la cuenta (IDs, tokens) quedan en el directorio temporal de la sesión; las pruebas usan una página sintética.

**Diagnóstico.**

- La salida PNG ya existía (`format: "png"`), pero no había plantillas medidas en píxeles ni un formato por defecto según el tipo.
- QuestPDF **trunca** los píxeles: 1600 px = 423.33 mm salía de 1599 px.
- **Error que ya existía:** desde QuestPDF 2026.9 las fuentes del sistema no se usan si no se habilitan, y una fuente que no existe detiene la generación. Elegir Arial, Times New Roman o Courier New en el editor (opciones disponibles desde la 0.7.0) hacía fallar el documento. Se encontró al importar un texto con la fuente "Canva Sans".

**Acción.**

- `TemplateDefinition.Kind`:
  - `image` usa salida PNG por defecto; `CreateDocumentRequest.Format` pasó a ser opcional.
  - 96 dpi: 1 px = 25.4/96 mm.
- Renderer:
  - `SnapToPixels` ajusta la página hacia arriba al píxel entero.
  - `UseEnvironmentFonts = true`.
  - `WithFontFallback` anota las fuentes faltantes que reporta QuestPDF y vuelve a generar sin ellas.
- Galería:
  - 5 plantillas `img-*` generadas con un script temporal fuera del repositorio. Se diseñan en px y se convierten a mm; en el repositorio quedan los JSON.
  - `Templates/Catalog/catalog.json` y los endpoints `catalog` y `sample-data`.
  - Se revisaron visualmente en PNG: se angostó el título del post para que no quedara sobre el círculo decorativo, y el círculo de la tarjeta de regalo se movió para que no cruzara la división.
- Importador `PptxTemplateImporter`:
  - Usa `DocumentFormat.OpenXml` 3.5.1.
  - Convierte textos, imágenes, formas, líneas, grupos (con su transformación) y fondo (de la diapositiva, del diseño o del patrón), y lee los colores del tema.
  - Lo que no se puede representar se reporta en `warnings`.
  - Endpoint: `POST /api/v1/templates/import/pptx`.
- Editor:
  - Modal "Nueva plantilla" con categorías y miniaturas generadas por el motor.
  - "Imagen en blanco" con tamaños predefinidos.
  - Modal "Importar desde Canva".
  - Tarjetas nuevas en Plantillas y galería con miniaturas en Inicio.
  - Tamaño en px y salida PDF o PNG en las propiedades de la página.
  - "Descargar PNG" en la vista previa.
- Enlace público de Canva:
  - `CanvaLinkImporter`: normaliza el enlace (`/edit` → `/view`, `canva.link` con redirección verificada), decodifica la cadena sin ejecutar código y descarga las imágenes solo de dominios de Canva.
  - Corrección tras la prueba del usuario: el enlace de "Copiar el enlace" (`canva.link/…`) fallaba con "Canva no muestra ese diseño sin iniciar sesión". Causa: `canva.link` redirige con 301 a `…/edit?utm_…`, y Canva responde 403 a esa página sin sesión, aunque `…/view` sí la entrega. El cliente `canva` ya no sigue redirecciones solo: `GetFollowingCanvaRedirectsAsync` revisa cada salto (https, dominio de Canva, máximo 5) y cambia el enlace del diseño a `/view`. Se probó con el enlace real (un `canva.link/…` del usuario): diseño "Escanea", 11 elementos. Hay una prueba nueva con 301 a `/edit`. Pruebas: 273.
  - Convierte texto, imagen, forma y fondo, y avisa de lo que no puede representar.
  - Endpoint: `POST /api/v1/templates/import/canva-link`.
  - Dashboard: tarjeta "Enlace de Canva" con su modal. La anterior pasó a llamarse "Importar desde Canva (.pptx)".
  - `ImportFieldNames` lo comparten los dos importadores.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: 273/273 correctas, incluidas las de PostgreSQL. Entre ellas:
  - Las 5 imágenes de la galería miden exactamente lo esperado (1080×1080, 1080×1920, 1600×900, 2000×1414, 1200×600) y no dejan expresiones sin resolver.
  - Arial, Times New Roman y Courier New se generan.
  - El importador, con un .pptx construido en la prueba, convierte:
    - una elipse en un círculo;
    - un texto en un campo, con estilo, alineación y márgenes;
    - una imagen en data URI;
    - un grupo escalado al doble en las coordenadas correctas;
    - el fondo.
  - Avisa de la rotación y la fuente, y rechaza un archivo inválido y una diapositiva inexistente.
  - Por la API:
    - el catálogo;
    - una plantilla de imagen sin `format` da PNG de 1600×900, y con `format: "pdf"` da PDF;
    - una de documento sigue dando PDF;
    - la importación por formulario crea la plantilla y se genera de inmediato;
    - un archivo inválido da 400.
- `npm run build` del editor (con `tsc --noEmit`) sin errores.
- Enlace real del usuario, importado con el código de producción en una prueba temporal (no queda en el repositorio porque depende de internet y de su cuenta). Resultado:
  - 4 textos con campo y mayúsculas, el QR, el recuadro, las hojas y el fondo, en las mismas posiciones que la vista previa de Canva.
  - Diferencias, todas con su aviso: las fuentes Atteron y Gistesy no están instaladas, y las hojas salen sin rotación ni transparencia.

**Pendiente.**

- Revisar el editor en el navegador después de publicar: las pantallas nuevas solo están verificadas por compilación.
- Probar con un .pptx real descargado de Canva. El importador se probó con un archivo generado que imita su estructura.
- Probar el enlace de Canva con otros diseños, en especial uno en px (por ejemplo, un post de 1080 × 1080). La unidad de página "A" (cm) está confirmada; otras se toman como px.
- Pendientes 25 a 28 de la guía.

---

## 2026-11-28 — Fase 7: cola durable, archivos en PostgreSQL, SSRF, servicio de Windows e Inicio del dashboard

**Contexto.** Después de la Fase 6 quedaban tres pendientes para salir a producción, y dos decisiones del usuario:

- Pendientes:
  - SSRF en imágenes y fondos por URL (pendientes 3, 10 y 18).
  - Cola en memoria y archivos en disco, que solo permitían una instancia (pendiente 7).
  - Trabajos perdidos al reiniciar (pendiente 8).
- Decisiones: **dónde publicar** (servicio de Windows en este servidor) y **con qué escalar** (PostgreSQL, que ya existe, en lugar de una cola externa y S3 o Blob).

Ya instalado el servicio, el usuario comparó el dashboard con el de la referencia (CraftMyPDF). Pidió una pantalla de inicio con guía, galería, actividad y acceso a la API.

**Diagnóstico.**

- `ChannelDocumentJobQueue` guardaba la petición solo en memoria. Un reinicio perdía los trabajos y una segunda instancia no los veía.
- `HttpImageLoader` usaba un `HttpClient` sin filtro de red. Los fondos por URL pasan por el mismo cargador.
- En la factura y la nota de crédito, los totales tenían posiciones fijas. Sin descuento quedaba un renglón vacío entre Subtotal e IVA.
- Problemas al usar el servicio:
  - La raíz `/` respondía 401 y parecía un error, pero no hay página en esa ruta.
  - La clave de administrador no sirve en el login del editor, que solo acepta keys de workspace.
  - El header de administración es `X-Admin-Key`, no `X-API-Key`. La guía inicial que se le dio al usuario tenía el header equivocado y se corrigió.
- Faltaba un endpoint para listar trabajos: solo existía `GET /api/v1/jobs/{id}`.

**Acción.**

- Cola durable:
  - Se agregaron `payload`, `locked_until` y `attempts` a `document_jobs`.
  - `ClaimNextAsync` toma el trabajo con `UPDATE … FOR UPDATE SKIP LOCKED` y le da un lease.
  - `FailAbandonedAsync` cierra los trabajos que superan `Jobs:MaxAttempts`.
  - `DocumentJobSignal` despierta al worker local y las demás instancias sondean cada `Jobs:PollIntervalSeconds`.
  - Al detener el servicio, `Interrupt()` suelta el lease.
- Archivos: `PostgresFileStorage` con la tabla `generated_files`, seleccionada por `Storage:Provider`. Migración `20261127185305_DurableJobQueueAndFiles`.
- SSRF: `HttpImageLoader` usa `SafeNetworkHandler` (`Images:AllowPrivateNetworks`, `false` por defecto y `true` en Development).
- Totales de factura y nota de crédito: los renglones se acomodan según haya descuento, IVA o retenciones.
- Servicio de Windows:
  - `UseWindowsService`, con la raíz de contenido en la carpeta del ejecutable.
  - Scripts `deploy/publish.ps1`, `install-service.ps1` y `uninstall-service.ps1`.
  - Publicado en `C:\ACCloud\DocumentStudio`, escuchando en `http://localhost:8080`, con la base `documentstudio_prod` y el usuario `documentstudio_app`.
  - El usuario instaló el servicio y creó el workspace "CFDI Manager" con `POST /api/admin/workspaces`.
- Dashboard:
  - `GET /api/v1/jobs?limit=` (de 1 a 100) con el filtro del workspace.
  - Pestaña **Inicio** (`dashboard/Home.tsx`) con guía de 4 pasos, galería CFDI de un clic, actividad, plantillas recientes y ejemplos de `curl`.
  - Las piezas comunes pasaron a `dashboard/shared.tsx`.
  - Pestaña **Plantillas** rediseñada (`dashboard/Templates.tsx`): recursos, inicio rápido, búsqueda por ID, acciones en bloque, exportar/importar JSON y duplicar. Se tomó como referencia el acomodo de la pantalla "Manage Templates" de CraftMyPDF, a partir de capturas del usuario. REA no pudo inspeccionarla porque no había un navegador con depuración remota. Los textos son propios y solo enlazan a recursos que existen en DocumentStudio.
- Despliegue: la primera vuelta de `publish.ps1` falló con "The process cannot access the file … Application.dll". Una instancia manual de la API (`--urls http://localhost:8081`, iniciada el 27/11 al probar el primer despliegue) tenía las DLL abiertas. El usuario la detuvo y volvió a publicar.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: 246/246 correctas, incluidas las de PostgreSQL. Entre ellas:
  - Workers concurrentes sin duplicar trabajos.
  - Lease vencido retomado.
  - Trabajo abandonado marcado `Failed`.
  - Archivos guardados y vencidos en PostgreSQL.
  - `GET /api/v1/jobs` devuelve solo los trabajos del workspace, del más nuevo al más viejo.
- `npm run build` del editor (con `tsc --noEmit`) sin errores.
- Servicio `ACCloud.DocumentStudio` en estado RUNNING. `/editor/` responde 200 y `/swagger` redirige. Con la key del workspace se entra al dashboard.

**Pendiente.**

- El servicio ya tiene la pestaña Inicio. Falta publicar otra vez para que tenga la pestaña Plantillas rediseñada, y revisarla en el navegador: hasta ahora solo está verificada por compilación.
- `publish.ps1` solo detiene el servicio. Si hay otra instancia corriendo desde la carpeta `app`, falla. Se podría hacer que la detecte y avise.
- Pendientes 23 y 24 de la guía: los archivos ocupan espacio en la base, y la actividad no incluye las generaciones directas.

---

## 2026-11-28 — Fase 6: galería CFDI, XML adjunto y formatos con fondo

**Contexto.** Fase 6 de la hoja de ruta. Los puntos 1 (CFDI → JSON) y 2 (QR del SAT, cadena original) estaban hechos desde la Fase 1. Faltaban:

- 3: galería de nota de crédito, pago y nómina;
- 4: anexar el XML;
- 5: PDF existente como fondo, marcado "más adelante" y hecho ahora.

**Diagnóstico previo.**

- El convertidor no leía ningún complemento salvo el timbre. Los CFDI relacionados no traían la descripción del tipo de relación.
- `/api/cfdi/render` usaba siempre `cfdi-factura`: un recibo de pago o de nómina salía casi vacío.
- QuestPDF 2026.9.2 tiene `DocumentOperation.AddAttachment` (con `AFRelationship`) y `UnderlayFile`, así que no hizo falta otra librería.
- QuestPDF no rasteriza PDFs, por eso un PDF de fondo no puede verse en la vista previa PNG. De ahí la decisión de ofrecer también fondo como **imagen**, que QuestPDF dibuja de forma nativa (PDF, PNG y lienzo).

**Decisiones.**

- **Aplanar los arreglos anidados.** Una sección repite un solo arreglo. Por eso el convertidor agrega listas planas (`relacionadosLista`, `complementoPago.documentos` con `numPago`) además de la estructura original.
- **Plantillas generadas a partir de la factura** con un script temporal (fuera del repo). Así las cuatro comparten encabezado, caja de folio, timbre y pie, y se versionan los JSON resultantes, con el mismo formato de un elemento por línea.
- **Plantilla por tipo de comprobante** cuando la petición no indica otra. Cambia el comportamiento solo para P, N y E, que antes salían mal.
- **XML adjunto opcional** (por defecto no), marcado `Alternative` como en Factur-X.
- **Fondo:** la imagen se estira a la página completa. El PDF va en orden de páginas y repite la última (`RepeatSourcePages = "z"`) para formatos con hoja de continuación. Si un fondo no carga, es un 400; una imagen normal que falla se omite, como siempre.

**Acción.**

- **TemplateEngine:**
  - catálogos `TipoRelacion`, `TipoNomina`, `PeriodicidadPago`, `TipoContrato`, `TipoJornada` y `TipoRegimenNomina`;
  - `CfdiComplementos` (Pagos 2.0/1.0 y Nómina 1.2, con totales, montos con letra y neto);
  - `relacionadosLista` y `tipoRelacionDesc`;
  - `PageDefinition.Background` y `BackgroundPdf`, con expresiones.
- **Rendering.Abstractions / Renderer:**
  - `PdfAttachment`;
  - `PdfProcessingOptions.Attachments` y `Background`;
  - `QuestPdfOperations` aplica fondo, marca de agua, adjuntos y cifrado, en ese orden;
  - `QuestPdfRenderer` dibuja la imagen de fondo y aplica el PDF de fondo.
- **API:**
  - `CfdiController.TemplateFor`, `attachXml` (JSON y query);
  - plantillas `cfdi-nota-credito.json`, `cfdi-pago.json` y `cfdi-nomina.json`, con sus `SampleData`.
- **Muestras:** `samples/cfdi/{nota-credito,pago,nomina}-ejemplo.xml`, ficticios y con los mismos sellos aleatorios de la factura, y sus PDF.
  - En el pago, la suma de bases e IVA de los documentos coincide con los totales.
  - En la nómina, percepciones + otros pagos − deducciones = total.
- **Editor:**
  - galería con nombre y descripción de cada plantilla;
  - "Fondo" en las propiedades de la página (subir archivo de hasta 5 MB como data URI, URL o expresión; quitar);
  - el lienzo dibuja la imagen de fondo a tamaño de página con las bandas pegadas, y avisa cuando hay PDF de fondo;
  - tipos `background` y `backgroundPdf`.

**Errores encontrados y corregidos.**

1. **El XML adjunto se llamaba `attachment-0.bin` dentro del PDF.** QuestPDF usa el nombre del archivo, no `AttachmentName`. Ahora cada adjunto se escribe con su nombre real (saneado) en una subcarpeta temporal. Lo detectó la prueba con PdfPig.
2. **Prueba intermitente de la Fase 3.** `Signed_Url_Validates_Only_Untampered` cambiaba el último carácter de la firma por `A`; si ya terminaba en `A`, la firma "alterada" era válida y la prueba fallaba (1 de cada 64 corridas). Pasó una vez en esta fase. Ahora el carácter siempre cambia. El código de firma estaba bien.
3. **Fondo estirado en el lienzo** si el contenido pasaba de una página (`background-size: 100% 100%` sobre la caja). Ahora se fija al tamaño exacto de la página.
4. En la verificación manual, un script de PowerShell usó rutas relativas con `[IO.File]`, que no siguen a `Set-Location`, así que no generó los PDF de ejemplo. Se repitió con rutas absolutas. No era un error de la API.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: **230/230** en tres corridas seguidas (antes eran 206). Las pruebas nuevas:
  - Convertidor: relacionados con descripción; pagos (2 pagos, 3 documentos aplanados con su número de pago, totales y monto con letra); nómina (catálogos, neto 12,406.73, importe = gravado + exento, otros pagos, antigüedad con diéresis).
  - Cada plantilla de la galería genera su ejemplo (páginas, título, UUID); montos de nómina y pago en el PDF.
  - Plantilla por tipo, 6 casos.
  - XML adjunto: nombre y contenido idénticos, leídos con PdfPig.
  - PDF de fondo debajo del contenido (texto de ambos); imagen de fondo presente en la página; fondo inválido → 400; fondo con expresión.
  - API en memoria: pago, nómina y nota de crédito por XML directo **sin indicar plantilla** y con `attachXml=true`; sin `attachXml` no hay adjuntos.
- API real, vistas previas revisadas a ojo: nota de crédito, recibo de pago y recibo de nómina con datos, tablas, totales, montos con letra, QR y timbre correctos.
- **Alineación de fondos:** con un formato de prueba como imagen (captura revisada) y como PDF (posiciones medidas con PdfPig), los datos quedaron en la **misma línea base** que las etiquetas del formato (y=697.1 y y=663.1).
- **Navegador real** (Edge sin interfaz): la galería muestra las 4 plantillas más "En blanco"; se creó un recibo de nómina con su árbol de datos y vista previa; al subir la imagen el lienzo muestra el fondo con las bandas pegadas, y al subir el PDF aparece el aviso. Sin errores de consola ni respuestas 4xx/5xx.
- **Limpieza:** se archivó la plantilla de prueba y se revocaron las keys temporales ("Prueba Fase 6" y "Ejemplos Fase 6"). Los archivos temporales con keys se borraron.

**Ampliación: traslado y prueba con CFDI reales.**

- **Contexto:** el usuario notó que faltaba el **traslado** y proporcionó cuatro CFDI reales timbrados: ingreso, egreso, nómina y traslado. Aclaró que el traslado vale $0 por naturaleza, porque solo ampara el transporte de la mercancía.
- **Privacidad:** los XML reales traen RFC, nombres y CURP. Se usaron **solo localmente**, en un directorio temporal fuera del repo; no se versionan ni se citan en la documentación. Se les quitó el atributo `Certificado`, que el convertidor no lee y no cambia el resultado. Para el repositorio se agregó un traslado ficticio, como los demás ejemplos.
- **Acción:**
  - plantilla `cfdi-traslado`, del mismo generador: mercancías sin precios ni totales, número de identificación, partidas y total de unidades, leyenda de traslado y CFDI relacionados;
  - `TemplateFor("T")` → `cfdi-traslado`;
  - galería del editor;
  - `SampleData/cfdi-traslado.json`;
  - `samples/cfdi/traslado-ejemplo.{xml,pdf}`;
  - en la nómina, el **subsidio causado** junto al concepto de otros pagos. El recibo real lo traía: se paga en $0 pero se informa lo causado.
- **Verificación con los CFDI reales** (`/api/cfdi/render?attachXml=true`, sin indicar plantilla). Los cinco se generaron con la plantilla correcta, en una página y con el XML adjunto. Las vistas previas se revisaron a ojo:
  - Ingreso (PPD, forma 99, sin serie): total, IVA y monto con letra correctos; la serie vacía se muestra como "-".
  - Egreso: título "NOTA DE CRÉDITO" y CFDI relacionado 01.
  - Nómina: emisor persona física; percepciones − deducciones = neto (coincide con el `Total` del XML); UUID en minúsculas tal como viene.
  - Traslado: 2 partidas y 12 unidades, sin precios, con el relacionado 05.
- **Pruebas:** **233/233** en dos corridas. Las nuevas: el traslado entra en la galería, `T` → traslado, sin precios, partidas y unidades; subsidio causado en la nómina.
- **Hallazgo previo, sin cambio:** en la factura y la nota de crédito queda un renglón vacío entre Subtotal e IVA cuando no hay descuento, porque las posiciones son fijas. Es cosmético y viene desde la Fase 1.
  - Pago (recibido después, con 1 pago y 4 documentos): lo pagado suma 100,868.96, igual a `MontoTotalPagos`; base e IVA 16 % de los totales; saldos insolutos en 0; el apóstrofe del nombre del receptor sale bien.
- Las keys temporales "Prueba CFDI reales" y "Prueba pago real" se revocaron.

**Pendiente.** Ver la guía de cambios 0.8.0, pendientes 18 a 22: SSRF en fondos por URL, PDF de fondo invisible en el lienzo, peso de los fondos en las versiones, nodos opcionales sin mostrar y las plantillas ya validadas con CFDI reales (pendiente 22 resuelto).

---

## 2026-11-28 — Fase 5: editor visual, dashboard y editor embebible

**Contexto.** Fase 5 de la hoja de ruta. El usuario eligió **React + TypeScript** (no Blazor) y el **alcance completo**: editor, vista previa, editor embebible con token y dashboard de plantillas y API keys. El consumo ya no aplica (Fase 4).

**Diagnóstico previo.**

- En el equipo están Node 26.13 y npm 11.20; no hacía falta ninguna carga de trabajo de .NET.
- **Versiones** con al menos dos semanas de publicadas (se revisaron las fechas en npm): React 19.3.1, Vite 8.3.8, `@vitejs/plugin-react` 6.3.0, TypeScript 6.0.3 (se evitó la 7, que cambia el compilador) y `@types/react` / `@types/react-dom` 19.3.0. Fijadas sin `^`, con `package-lock.json`.
- El modelo de plantilla en C# se serializa en camelCase con `type` como discriminador. El editor lo refleja en `types.ts`.

**Decisiones de diseño.**

- **Un solo servidor:** la API sirve el editor compilado en `/editor/`. No hace falta CORS, y la CSP puede ser estricta (`script-src 'self'`, `connect-src 'self'`).
- **La API key nunca llega al navegador.**
  - El dashboard la cambia por una **sesión de workspace** (`dse_…`, 8 h) que vive en `sessionStorage`.
  - El embebido recibe una **sesión de plantilla** creada por el servidor de la app anfitriona, en el **fragmento** de la URL. Así no viaja al servidor, no queda en logs y no sale en el `Referer`.
- **Sesiones sin estado:** JSON firmado con HMAC (workspace, key, plantilla, expiración). No hay tabla. Cada uso revisa que la key siga activa y el workspace no esté suspendido, así que revocar la key corta sus sesiones.
- **Restricción de la sesión de plantilla** como requisito de autorización sobre ruta y método, dentro de la política por defecto: así ningún endpoint nuevo queda abierto por olvido. Una sesión de workspace no puede crear otra de workspace, para que no se pueda alargar.
- **Lienzo propio** con eventos de puntero (sin librerías de arrastre): mover, 8 asas de redimensionado, altura de banda arrastrable, ajuste a 1 mm, zoom.
  - El historial agrupa un arrastre en un paso (`begin`/`update`/`end`).
  - Las bandas se dibujan apiladas al ancho útil; la paginación real se ve en la vista previa.
- **Vista previa con el motor real** (`POST /api/v1/preview`, PNG por página) en lugar de imitar el render en el navegador. Se pide medio segundo después del último cambio y conserva el último JSON válido de los datos de prueba.

**Acción.**

- **Application:**
  - `EditorSessions.cs`: `CredentialKind`, `EditorOptions`, `EditorSessionTokens`, `EditorSessionService` y `SessionNotAllowedException` (403);
  - `ApiKeyAuthenticator` acepta `dse_…`;
  - `IApiKeyRepository.FindByIdAsync`.
- **API:**
  - `EditorController` (`/editor-sessions`, `/editor/session`, `/preview`);
  - `TemplateSessionScopeHandler`;
  - claims de la credencial;
  - motivo del 403 en `HttpContext.Items`;
  - `EditorHosting` (archivos estáticos, rutas del editor, CSP con `frame-ancestors` configurable);
  - destino MSBuild `PublishEditor`, que corre `npm ci` y `npm run build` al publicar; `-p:SkipEditorBuild=true` lo omite;
  - `Templates/SampleData/cfdi-factura.json`, que `from-builtin` usa si la petición no trae datos.
- **Editor** (`src/ACCloud.DocumentStudio.Editor`, unas 3,000 líneas de TypeScript):
  - acceso con API key;
  - dashboard: plantillas (crear en blanco o desde la factura, archivar, código para incrustar) y API keys (crear y mostrar una sola vez, regenerar, revocar);
  - editor: paleta, bandas (agregar, reordenar, encabezado y pie), propiedades por tipo, árbol de campos (inserta `{{data.…}}` o `{{row.…}}` según la sección y liga arreglos a `dataSource`), JSON de prueba con validación, vista previa paginada y en PDF, versiones (abrir, restaurar, publicar);
  - atajos de teclado; aviso de cambios sin guardar; `postMessage` al anfitrión al guardar.
- **User-secrets de desarrollo:** `Editor:SigningKey`, generada al azar.

**Errores encontrados y corregidos.**

1. **`GET /editor/` respondía 302 hacia sí mismo.** La ruta `/editor` del redirect también coincide con `/editor/`, porque las plantillas de ruta ignoran la barra final. Se quitó el redirect; la ruta comodín sirve `index.html` en ambos casos. La prueba ahora revisa los dos.
2. **La factura incluida no tenía datos de prueba.** La revisión visual mostró el editor con `{}` y una vista previa sin datos, mientras el modal decía "con datos de prueba". Se agregó `Templates/SampleData/cfdi-factura.json`, generado del XML de ejemplo con el convertidor real (32 conceptos), y `from-builtin` lo usa.
3. **`/favicon.ico` → 401** en cada página del editor. Se agregó un ícono SVG incrustado en `index.html`.
4. **El build de TypeScript** detectó una prop duplicada y variables sin usar en `Canvas.tsx`. Corregido; `npm run build` corre `tsc --noEmit` antes de compilar.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: **206/206** (antes eran 177). Las pruebas nuevas:
  - Tokens: ida y vuelta, vencimiento con reloj manual, firma alterada, otra clave, clave corta.
  - 17 casos de rutas permitidas o negadas para la sesión de plantilla; `frame-ancestors` solo acepta orígenes http(s).
  - API en memoria: vista previa PNG y PDF, error de expresión → 400, `/editor` sin key y con CSP, sesión de workspace con API key, duración inválida.
  - PostgreSQL real:
    - la sesión de workspace funciona como la key pero no se alarga;
    - la sesión de plantilla guarda la v2 y ve su vista previa, y recibe 403 en otra plantilla, el listado, publicar, archivar, keys, documentos y crear sesiones;
    - regenerar la key cierra la sesión (401);
    - sesión para la plantilla de otro workspace → 404;
    - la plantilla incluida trae sus 32 conceptos.
- `npm run build`: sin errores de tipos; 277 KB de JS (85 KB comprimido) y 14 KB de CSS.
- **Navegador real** (Edge sin interfaz con `puppeteer-core`, instalado en un directorio temporal, fuera del repo), contra `documentstudio`:
  - el token se quita de la URL;
  - al entrar con API key, la key **no** queda en `sessionStorage` y el token sí;
  - el modal ofrece "En blanco" y "Factura CFDI";
  - se crea la plantilla y el árbol de campos inserta `{{data.emisor.regimenFiscalDesc}}`;
  - el rectángulo se agrega con un clic;
  - arrastrar marca "cambios sin guardar" y Ctrl+Z lo revierte;
  - guardar → "Guardado como versión 2";
  - la vista previa con datos da **2 páginas** (32 conceptos);
  - las versiones muestran v2 y v1;
  - el embebido dentro de un iframe no muestra "volver" ni "Publicar", guardó la v3 y la página anfitriona recibió `{"type":"documentstudio:saved",…,"version":3}`;
  - con la sesión de plantilla, `/editor/` regresa a la plantilla;
  - **sin errores de consola, sin violaciones de CSP y sin respuestas 4xx/5xx**.
- Capturas revisadas: dashboard, editor con selección, árbol de datos, vista previa con datos e iframe.
- `dotnet publish -c Release`: incluye `wwwroot/editor` (con `.br`/`.gz`) y `Templates/SampleData`.
- **Limpieza:** se archivaron las 2 plantillas de prueba y se revocaron las 2 keys de prueba. En el workspace "Predeterminado" queda activa solo "Desarrollo local". El archivo temporal con la key se borró.

**Pendiente.** Ver la guía de cambios 0.7.0, pendientes 13 a 17: lienzo aproximado, sin guías de alineación ni selección múltiple, tipos TS a mano, `postMessage` a `*` y deshacer letra por letra en los textos.

---

## 2026-11-27 — Fase 4: workspaces y API keys (uso ilimitado)

**Contexto.** Fase 4 de la hoja de ruta. El usuario decidió tres cosas:

- **Todas** las rutas exigen API key (incluidas `/api/render` y `/api/cfdi/*`), salvo Swagger y la descarga firmada. Rompe compatibilidad a propósito.
- El alta de workspaces se hace con una **clave de administrador** en configuración, no con un comando de consola.
- La app es de **uso ilimitado**: sin créditos, cuotas, planes ni registro de consumo.

**Historia del cambio.**

- La primera versión incluía planes (`free`/`pro`/`unlimited`), créditos (PDF = 1, PNG = 0.5), cuota mensual (402), límite de tasa por plan (429), tabla `usage_records`, endpoint de transacciones y retención por plan. Se terminó y se verificó (183 pruebas y la API real).
- Al revisarla, el usuario pidió quitar "Consumo y Planes".
- Como nada estaba en un commit, la base `documentstudio` se **revirtió** a `AddDocumentJobs` (`dotnet ef database update AddDocumentJobs`) y la migración se **regeneró** sin `plan` ni `usage_records`. Así el historial de migraciones no carga una tabla que se crea y se borra. Al revertir se perdieron los workspaces y keys de prueba de esa primera versión; las plantillas se conservaron.

**Decisiones de diseño.**

- **Aislamiento con un filtro global de EF Core** en plantillas, versiones y trabajos. Toma el workspace de un `IWorkspaceContext` con alcance por petición, que EF lee en cada consulta. Así un servicio que olvide filtrar no puede filtrar datos de otro workspace; un id ajeno responde 404, igual que uno inexistente. Sin workspace (administración, recuperación de trabajos, limpieza) no se filtra.
- **Keys con SHA-256, no bcrypt.** El secreto son 256 bits aleatorios, así que no se puede atacar por diccionario. Un hash lento solo sumaría latencia a cada petición. La búsqueda es por prefijo (índice único) y la comparación, en tiempo constante.
- **Límite de tasa solo sin key válida** (por IP, 120/min). No limita el uso de la app; frena intentos de adivinar keys y el abuso de las rutas abiertas. Con key válida no hay limitador.
- **Retención global:** `Jobs:RetentionDays` (30) borra los trabajos terminados. Los archivos vencen con su URL, como en la Fase 3.
- **Datos existentes:** la migración crea el workspace "Predeterminado" (id fijo) y le asigna todo; luego quita el valor por defecto de las columnas.

**Acción.**

- **Domain:**
  - entidades `Workspace` (nombre, estado) y `ApiKey` (prefijo, hash, revocación, `Touch` cada 5 min como máximo);
  - `WorkspaceId` en `Template` y `DocumentJob` (este último también `ApiKeyId`);
  - interfaces `IWorkspaceContext`, `IWorkspaceRepository`, `IApiKeyRepository` e `IDocumentJobRepository.DeleteFinishedBeforeAsync`.
- **Persistence:**
  - filtros globales;
  - tablas `workspaces` y `api_keys` (índice único por prefijo);
  - repositorios;
  - migración `AddWorkspacesAndApiKeys`, editada a mano para insertar el workspace "Predeterminado" antes de las llaves foráneas.
- **Application:**
  - `WorkspaceContext`, que no se puede cambiar una vez fijado;
  - `ApiKeyFormat` y `ApiKeyAuthenticator`;
  - `AccountService` (cuenta, keys y administración; no permite revocar la última key activa y admite hasta 20);
  - `TemplateService` y `DocumentJobService` toman el workspace del contexto.
- **Infrastructure:**
  - el worker fija el workspace del trabajo antes de procesarlo;
  - `RetentionCleanupService` corre cada hora.
- **API:**
  - manejadores `ApiKey` (`X-API-Key` o `Bearer`) y `AdminKey` (comparación en tiempo constante); 401 y 403 como ProblemDetails;
  - política de respaldo y `[AllowAnonymous]` en `FilesController`;
  - limitador por IP sin key, con 429 y `Retry-After`;
  - `AccountController` y `WorkspacesAdminController`;
  - esquemas de seguridad en Swagger (botón "Authorize").
  - `RenderController` y `CfdiController` quedaron igual que en 0.5.0: la política global ya exige la key.
- **User-secrets de desarrollo:** `Admin:ApiKey`, generada al azar.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: **177/177** (antes eran 156). Las pruebas nuevas:
  - Unitarias: formato y unicidad de keys, keys mal formadas, frecuencia de `LastUsedAt`, revocación, contexto que no se puede cambiar.
  - API en memoria, sin base: 401 sin key o con key inválida, `Bearer` aceptado, descarga firmada sin key, **200 peticiones seguidas con key sin límite**, 429 por IP sin key, administración deshabilitada sin clave, una key de workspace no entra a `/api/admin`.
  - PostgreSQL real: la migración dejó el workspace "Predeterminado"; **aislamiento** (B recibe 404 en detalle, versiones, generar y archivar plantillas de A, y su lista está vacía); crear, listar sin exponer, revocar (409 si es la última), regenerar; suspender (403) y reactivar; nombre vacío (400); retención (borra solo los trabajos terminados y viejos); trabajo asíncrono de punta a punta con webhook firmado.
- API levantada contra `documentstudio`, con la migración regenerada:
  - "Predeterminado" conserva las 2 plantillas;
  - `GET /api/v1/account` ya no trae plan ni consumo;
  - generar PDF → 200;
  - **150 peticiones seguidas con key → 150 veces 200**;
  - un workspace nuevo pide la plantilla del "Predeterminado" → 404;
  - `/api/v1/transactions` ya no existe → 404.
- Datos que quedan en `documentstudio`: el workspace "Predeterminado", con la key "Desarrollo local" (no se guardó en ningún archivo; si hace falta, se emite otra), y "Cliente demo", de la prueba de aislamiento.

**Pendiente.** Ver la guía de cambios 0.6.0 y los pendientes 11 y 12 (límite por IP en memoria, sin dashboard).

---

## 2026-11-27 — Fase 3: entrega por URL, trabajos asíncronos y operaciones PDF

**Contexto.** Fase 3 de la hoja de ruta: entrega por URL con expiración, generación asíncrona con webhook, unir PDFs y protegerlos con contraseña.

**Diagnóstico previo.**

- El roadmap pedía verificar si QuestPDF trae merge y cifrado. Se revisó el XML de documentación de QuestPDF 2026.9.2: `DocumentOperation` incluye `LoadFile`, `MergeFile`, `OverlayFile`/`UnderlayFile`, `AddAttachment` y `Encrypt` (40, 128 y 256 bits). Usa `questpdf_qpdf.dll`, que viene en el paquete para Windows, Linux y macOS. No hace falta PdfSharp ni qpdf aparte.
- `DocumentOperation` trabaja con **rutas de archivo**, no con bytes. Cada operación usa una carpeta temporal propia que se borra al terminar.
- La API de rotación de QuestPDF (`Rotate`) gira alrededor del centro; sirve para la marca de agua.

**Decisiones.**

- **Marca de agua por overlay**, no dentro del render de la plantilla. Así también se aplica a los PDFs subidos al unir. Se dibuja en una página cuadrada de 612 pt: qpdf reduce la página de overlay hasta que cabe en la de destino y la centra, así que funciona con cualquier tamaño u orientación.
- **Los datos de la petición asíncrona no se guardan** en la base (pueden traer datos fiscales y PDFs de varios MB). Solo se guardan el estado y el resultado. Lo que cuesta: tras un reinicio, los trabajos pendientes se marcan `Failed`. Solo se marcan los creados antes del arranque, para no tocar los que lleguen mientras arranca.
- **URL firmada por la propia API** (`/api/v1/files/{id}`), con HMAC de `{id}.{expires}`. Es el mismo modelo que una URL prefirmada de S3; al cambiar a S3 solo cambia `IFileStorage`/`IFileUrlSigner`.
- **Protección SSRF en webhooks** dentro del `ConnectCallback` de `SocketsHttpHandler`: se valida la IP a la que realmente se conecta. Sin proxy y sin seguir redirecciones.

**Acción.**

- **Rendering.Abstractions:** `IPdfOperations`, `PdfProcessingOptions`, `PdfWatermark` y `PdfProtection`.
- **Renderer:** `QuestPdfOperations`.
- **Domain:** entidad `DocumentJob`, que valida las transiciones de estado; enums `DocumentJobKind`, `DocumentJobStatus` y `WebhookStatus`; `IDocumentJobRepository`.
- **Persistence:**
  - `DocumentJobRepository` (`FailUnfinishedAsync` con `ExecuteUpdate`);
  - migración `AddDocumentJobs`;
  - sin cadena de conexión, el error se lanza al abrir la conexión (interceptor) en lugar de al crear el DbContext.
- **Application:**
  - `DocumentOutputValidator` (output, expiración, webhook, contraseña, marca de agua y elementos del merge);
  - `DocumentService.MergeAsync`/`ValidateAsync`;
  - `DocumentDelivery`;
  - `DocumentJobService`, que valida y responde 400/404 **antes** de encolar;
  - `DocumentJobProcessor`;
  - opciones `Storage`, `Jobs` y `Webhooks`.
- **Infrastructure (proyecto nuevo):** almacenamiento local con escritura atómica (el `.json` de metadatos se escribe al final), firma HMAC, limpieza periódica, cola con Channels, worker con N tareas, envío de webhooks con reintentos y `SafeNetworkHandler`.
- **API:**
  - `DocumentsController` (`/merge`, `/async`, `/merge/async`, `output=url`);
  - `JobsController` y `FilesController` (403/410/404, `no-store`, `nosniff`);
  - `PublicBaseUrl`;
  - 503 cuando la cola está llena;
  - `appsettings` con las secciones nuevas y `AllowPrivateNetworks` solo en Development;
  - `App_Data/` en `.gitignore`.
- **User-secrets de desarrollo:** se agregaron `Storage:SigningKey` y `Webhooks:SigningKey`, generadas al azar y fuera del repo.

**Errores encontrados y corregidos.**

1. **`/merge` solo con PDFs habría respondido 503 sin base.** `DocumentsController` depende de los repositorios, y el DbContext lanzaba `DatabaseNotConfiguredException` al construirse. Ahora se crea con un host inválido y un interceptor que lanza la excepción al abrir la conexión. Los 503 existentes se conservan (prueba `Stored_Templates_Return_503_Without_Database`).
2. **Pruebas de PostgreSQL en paralelo.** Con dos clases usando `IClassFixture<PostgresFixture>`, xUnit recreaba `documentstudio_test` dos veces a la vez ("no existe la base de datos"). Se cambió a una colección compartida.

**Verificación.**

- `dotnet build`: 0 errores, 0 advertencias. `dotnet test`: **156/156** correctas en tres corridas seguidas (antes eran 82). Las pruebas nuevas:
  - Operaciones PDF, leídas con PdfPig: orden y número de páginas al unir; marca en cada página; sin contraseña no abre, con ella sí; PDF dañado → 400.
  - Validación de opciones.
  - Almacenamiento: guardar, abrir y borrar vencidos.
  - Firma: rechaza id, expiración, firma o clave alterados.
  - `IsPublic`, con 15 direcciones.
  - Webhook: reintento ante 5xx, sin reintento ante 4xx, firma y id de entrega repetido.
  - Procesador: éxito, fallo, sin webhook, cola llena y transiciones de estado.
  - API en memoria: merge → URL → descarga → 403 → 410.
  - **Punta a punta con PostgreSQL:** la API en memoria con `documentstudio_test` encola un CFDI con marca de agua; un `HttpListener` local recibe el webhook, se verifica la firma HMAC y se descarga el PDF con la marca.
- API levantada contra `documentstudio`, con la plantilla "Factura CFDI (desarrollo)":
  - `output=url` → JSON; la descarga da 200 y 31,208 bytes; con la firma alterada, 403.
  - Contraseña y marca de agua → el PDF tiene `/Encrypt /Filter /Standard /V 5 /R 6` (AES-256).
  - Merge (plantilla con marca + PDF subido) → 200, `paquete.pdf`, 2 páginas.
  - **Posición de la marca**, medida con PdfPig: centro de las letras en (307, 395) contra el centro de página (306, 396), 45° y el color pedido. Edge sin interfaz no rasteriza PDFs, por eso no hay captura.
  - Errores: png con password, expiration de 99999 y base64 que no es PDF → 400 con mensaje claro.
  - `/async` → 202 con `Location`; luego `Succeeded` con URL descargable.
  - `/async` con webhook a una ruta inexistente → `Succeeded`, webhook `Failed` tras **1** intento ("404 Not Found"), sin reintentar.
  - Un trabajo inexistente → 404.
- Datos que quedan en `documentstudio`: los trabajos de prueba en `document_jobs` y los archivos en `App_Data/files`, que se borran solos al vencer.

**Pendiente.** Ver la guía de cambios 0.5.0, "Límites de esta versión", y los pendientes 7 a 10.

---

## 2026-11-26 — Fase 2: plantillas guardadas en PostgreSQL

**Contexto.** Fase 2 de la hoja de ruta con PostgreSQL. El usuario eligió usar el servidor local (PostgreSQL 18 como servicio de Windows, puerto 5432) en lugar de un contenedor.

**Diagnóstico previo.**

- En el equipo están PostgreSQL 18.6 corriendo, `dotnet ef` 10.0.15 y Docker Desktop (apagado).
- **Credenciales:** a pedido del usuario se buscaron en el equipo. No hay `pgpass.conf`, y `pg_hba.conf` exige `scram-sha-256`. Se encontró la variable de entorno `CFDI_POSTGRES_PASSWORD`, que funciona con el usuario `postgres`. La contraseña nunca se mostró ni se escribió en el repo.
- En el servidor ya existían las bases `accloud`, `cfdi_mailer`, `cfdi_manager` y `cfdi_sender`. **No se tocaron**; se crearon solo `documentstudio` y `documentstudio_test`.
- **Paquetes:** las últimas versiones de Npgsql EF y EF Design (11.0) son para .NET 11; se fijaron Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4 y Microsoft.EntityFrameworkCore.Design 10.0.15.

**Acción.**

- **`Rendering.Abstractions` (proyecto nuevo):** modelos de render, `IDocumentRenderer` y `DocumentValidationException`. TemplateEngine ya no referencia al Renderer (QuestPDF).
- **Domain:** `Template` con estado, versión actual y versión publicada; `AddVersion`, `Publish`/`Unpublish`, `Archive` y `ResolveVersion`. `TemplateVersion` es inmutable y guarda definición, datos de prueba y comentario. Excepciones `DomainValidationException` (400) y `DomainConflictException` (409). Se borró la carpeta vacía `Value Objects`.
- **Persistence:**
  - `DocumentStudioDbContext`, con esquema `document_studio`, snake_case, `jsonb` e índice único `(template_id, version_number)` contra versiones duplicadas por concurrencia;
  - `TemplateRepository`: búsqueda `ILIKE` con escape; la violación de unicidad se traduce a 409;
  - `DependencyInjection`: la cadena se lee al crear el DbContext; si falta, 503;
  - `DatabaseMigrator`, `DesignTimeDbContextFactory` y la migración `InitialCreate`.
- **Application:**
  - `TemplateService` (CRUD, versiones, publicar, restaurar, validación de expresiones al guardar);
  - `DocumentGenerator`, sin base;
  - `DocumentService`, con plantillas guardadas;
  - `NotFoundException` (404).
- **Contracts:** peticiones y respuestas de plantillas, `PagedResponse`, `CreateDocumentRequest`; `CfdiRenderRequest` con `templateId`/`version`.
- **API:**
  - controladores `V1/TemplatesController` y `V1/DocumentsController`;
  - `CfdiController` acepta plantilla guardada;
  - `BuiltInTemplatesController` (renombrado);
  - manejador de errores con 404/409/503;
  - `UserSecretsId`, cadena de conexión en user-secrets (armada con `CFDI_POSTGRES_PASSWORD`) y `MigrateOnStartup` en Development.

**Errores encontrados y corregidos.**

1. **Swagger respondía 500 desde 0.3.0.** Causa: dos acciones con el mismo método y ruta (variantes JSON y XML de `/api/cfdi/*`). Las variantes XML se ocultaron de Swagger con `ApiExplorerSettings(IgnoreApi = true)` y siguen funcionando.
2. **`/api/cfdi/render` con plantilla incluida respondía 503 sin base.** Lo encontró la prueba nueva `ApiSmokeTests`. `CfdiController` dependía de `DocumentService` → repositorio → DbContext. Se separó `IDocumentGenerator` (sin base) de `IDocumentService`, y el servicio con base solo se resuelve si llega `templateId`.
3. **Errores de conexión en el log** al crear la base desde cero: se consultaban migraciones pendientes antes de que la base existiera. Ahora se llama directo a `MigrateAsync`.

**Verificación.**

- `dotnet build`: 0 errores. `dotnet test`: **82/82** correctas, 0 omitidas. Incluyen 3 pruebas contra PostgreSQL real (jsonb, versiones, conflicto de concurrencia → `DomainConflictException`, búsqueda y archivadas) y 4 pruebas de API en memoria (Swagger, CFDI sin base, 503 sin base, 400).
- API levantada contra `documentstudio`. Flujo completo:
  - crear desde la incluida → v1;
  - listar;
  - nueva versión (nombre del emisor en rojo) → v2, conservando los datos de prueba;
  - publicar la v1;
  - generar sin versión → usa la v1 (mismo tamaño que la incluida);
  - PNG de la v2 → se revisó, nombre en rojo, `X-Total-Pages: 2`;
  - CFDI con `templateId` (XML y JSON) → 200;
  - historial con `isCurrent`/`isPublished` correctos;
  - restaurar la v1 → v3 con el color original;
  - expresión inválida → 400;
  - id inexistente → 404;
  - archivar → 204, y generar después → 404;
  - el listado oculta las archivadas.
- Swagger genera 15 rutas.
- Datos que quedan en `documentstudio`: "Factura ACCloud" (archivada, de la prueba) y "Factura CFDI (desarrollo)" (activa, para seguir probando).

**Pendiente.**

- Sin autenticación: Fase 4.
- En desarrollo se usa el superusuario `postgres`; para servidores, crear un usuario dedicado.

---

## 2026-11-25 — Fase 1: motor de secciones y representación impresa de CFDI

**Contexto.** Arranque de la Fase 1 de [ANALISIS-Y-ROADMAP.md](ANALISIS-Y-ROADMAP.md), con una factura CFDI como caso de prueba.

**Diagnóstico previo.**

- Se revisó la API de QuestPDF 2026.9.2 en su XML de documentación. Hay `Layers`, `OffsetX/OffsetY`, `Unconstrained`, `ScaleToFit`, `BreakAnywhere`, `CurrentPageNumber`/`TotalPages` y `Svg`. No hay `TranslateX` ni una forma de recortar contenido.
- QuestPDF no genera códigos de barras; se agregó ZXing.Net 0.16.11 (salida SVG).

**Acción.**

- **Modelo de plantilla:** `header` / `sections[]` / `footer`; secciones con `dataSource` y `visibleIf`; medidas en mm; tamaños de página predefinidos. `elements` sin sección se conserva por compatibilidad.
- **Expresiones:** parser propio, raíces `data` / `row` / `rowIndex` / `rowNumber` / `sys`, 23 funciones, importe con letra. Cache de expresiones con tope de 10,000.
- **Render:** cada sección es una banda de altura fija con capas en posición absoluta. Header y footer van en cada página. `{{sys.pageNumber}}` y `{{sys.totalPages}}` pasan como marcadores Unicode de uso privado y QuestPDF los resuelve al paginar. El texto que no cabe se escala.
- **Elementos:** text, image (URL/data URI/base64 con límite de 5 MB), line, rect, qr, barcode.
- **CFDI:** `CfdiXmlConverter` (XML 3.3/4.0 a JSON, DTD prohibido, catálogos, `qrUrl`, `cadenaOriginalTimbre`, `totalConLetra`). Plantilla `cfdi-factura.json`. Endpoints `/api/cfdi/render` y `/api/cfdi/data`, con XML en JSON o directo en el body.
- **API:** `POST /api/render/preview` (PNG por página), `GET /api/templates/builtin`, `ValidationExceptionHandler` (400 ProblemDetails) y `AllowOutOfOrderMetadataProperties`.
- **Muestras:** `samples/cfdi/factura-ejemplo.xml` es un CFDI 4.0 ficticio con RFC de prueba del SAT, 32 conceptos y sellos aleatorios no válidos. Se generó con un script fuera del repo. `factura-ejemplo.pdf` es su resultado.
- Eliminados `RenderPage`, `ILayoutEngine`, `SimpleLayoutEngine` y `ElementType` (sin uso).

**Verificación.**

- `dotnet build` de la solución: 0 errores. `dotnet test`: **57/57** correctas (expresiones, importe con letra, compilador, JSON de secciones, CFDI, render de punta a punta con conteo de páginas).
- API levantada:
  - `POST /api/cfdi/render` con el XML de ejemplo → 200, PDF de 2 páginas. Se revisaron las vistas previas: encabezado y pie repetidos, conceptos que pasan a la página 2, "Página X de 2", QR, sellos cortados en cualquier carácter, totales e importe con letra correctos.
  - Errores: sin `type`, expresión con sintaxis inválida, función inexistente y XML que no es CFDI → 400 con mensaje claro, sin stack trace.
  - El contrato 0.2 (elementos sin sección, `type` en otra posición) → 200.
  - El ejemplo del `.http` → 200; vista previa revisada.

**Pendiente.** Ver "Pendientes conocidos" en la guía de cambios: SSRF en imágenes por URL, altura automática de texto, validar el QR contra el verificador del SAT y desacoplar capas (Fase 2).

---

## 2026-11-25 — Análisis de producto de referencia y hoja de ruta

**Contexto.** Se pidió analizar un SaaS de generación de PDF por plantillas (CraftMyPDF) para definir cómo construir algo similar con DocumentStudio.

**Diagnóstico.**

- El dashboard requiere sesión. El navegador del usuario no tenía depuración remota, así que REA no pudo verlo.
- Se abrió Edge con un perfil aislado y depuración remota (`127.0.0.1:9222`). La referencia pública de la API se inspeccionó con REA `inspect_web_page` (evidencia `ev_fa31c1c323c351fa98787f31eb3830bd006c9e55035886b3d96c9d2ffe68828b`). De ahí salen 26 operaciones, los nombres de campos y las regiones.
- Las páginas públicas (features, pricing, seguridad, e-sign) se leyeron para conocer el editor, los planes y la arquitectura declarada.
- Con la sesión del usuario en ese Edge:
  - Bundle del dashboard (`analyze_web_bundle`): app renderizada en el servidor; el editor está en un bundle de 5.7 MB que no se pudo procesar a tiempo.
  - Diseñador con una plantilla de ejemplo (`inspect_web_page` + captura, evidencia `ev_32cc7d78…869a9c9`), solo lectura. Se observaron secciones Header/Normal/Footer con *data-binding*, componentes (Text, Image, Rectangle, Line, QR, Bar-code), expresiones `data.` / `row.` / `sys.` y funciones `ifNull` y `sum`.
  - No se observó el JSON interno de la plantilla.

**Acción.** Se creó [ANALISIS-Y-ROADMAP.md](ANALISIS-Y-ROADMAP.md) con la comparación contra el estado actual y una hoja de ruta en 6 fases. La Fase 6 propone un diferenciador: representación impresa de CFDI 4.0.

**Verificación.** No aplica (documento de análisis; no cambia código).

**Pendiente.** Decidir base de datos, almacenamiento y tecnología del editor; arrancar la Fase 1.

---

## 2026-11-25 — Reorganización de carpetas y limpieza

**Contexto.** La carpeta del Renderer tenía un nivel `Render/` que no coincidía con los namespaces declarados (`Renderer.Interfaces`, `Renderer.Layout`, `Renderer.Services`). `SimpleLayoutEngine` estaba en `Render/Models/`, pero su namespace es `Layout`, y en `Render/Interfaces/` había otro `SimpleLayoutEngine.cs` vacío. La solución `.slnx` solo listaba el proyecto de tests.

**Acción.**

- Respaldo previo del proyecto (sin `bin/` ni `obj/`) en `respaldo-antes-reorganizar.tgz`, en el directorio temporal de la sesión.
- Movidos:
  - `Renderer/Render/Interfaces/IDocumentRenderer.cs` → `Renderer/Interfaces/`
  - `Renderer/Render/Layout/ILayoutEngine.cs` → `Renderer/Layout/`
  - `Renderer/Render/Models/SimpleLayoutEngine.cs` → `Renderer/Layout/`
  - `Renderer/Render/Services/QuestPdfRenderer.cs` → `Renderer/Services/`
  - `Api/primer-documento.pdf` → `samples/`
- Eliminados (vacíos o de plantilla): `Render/Interfaces/SimpleLayoutEngine.cs`, `TemplateEngine/Services/TestCompiler.cs`, los seis `Class1.cs`, `UnitTest1.cs` y la carpeta vacía `ACCloud PDF Builder/`.
- `ACCloud.DocumentStudio.slnx`: agregados los 7 proyectos de `src/` en la carpeta de solución `/src/`.
- Creadas las carpetas `docs/` y `samples/`.
- No se modificó ningún `namespace` ni `using`.

**Verificación.**

- `dotnet build ACCloud.DocumentStudio.slnx` → 0 errores, 0 advertencias.
- `dotnet test` → 3/3 pruebas correctas.
- `POST /api/render` de punta a punta → `200 application/pdf`, 6497 bytes.

**Pendiente.**

- Queda la carpeta vacía `src/ACCloud.DocumentStudio.Renderer/Render/Interfaces/`: Windows la reportó en uso ("Device or resource busy"), probablemente porque el editor la tiene abierta. Se puede borrar a mano después de cerrar VS Code. No afecta la compilación.

---

## 2026-11-25 — `POST /api/render` no generaba el PDF

**Contexto.** Al hacer POST a `/api/render` no se generaba el documento.

**Diagnóstico.**

- Se levantó la API y se envió un POST con un elemento de texto. Respuesta: **500 Internal Server Error**:
  ```
  System.NotSupportedException: Deserialization of interface or abstract types is not supported.
  Type 'ACCloud.DocumentStudio.TemplateEngine.Models.ElementDefinition'. Path: $.template.elements[0]
  ```
- Causa: `TemplateDefinition.Elements` es `IList<ElementDefinition>` y `ElementDefinition` es `abstract`. System.Text.Json no sabe qué clase concreta crear, así que falla al deserializar el body, **antes** de entrar al controller. Ni `TemplateCompiler` ni `QuestPdfRenderer` llegaban a ejecutarse.

**Acción.**

- `TemplateEngine/Models/ElementDefinition.cs`: agregados
  `[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = FailSerialization)]` y
  `[JsonDerivedType(typeof(TextElementDefinition), "text")]`.
- `Api/ACCloud.DocumentStudio.Api.http`: reemplazado el ejemplo `GET /weatherforecast` (de la plantilla, ya no existe) por un `POST /api/render` válido.
- `tests/.../TemplateDefinitionJsonTests.cs` (nuevo):
  - Deserializa un elemento con `"type": "text"` y comprueba que sea `TextElementDefinition` con sus valores.
  - Comprueba que un elemento sin `type` sea rechazado.

**Verificación.**

- Mismo POST con `"type": "text"` → **200 OK**, `application/pdf`, PDF válido (`%PDF-1.4`).
- Pruebas unitarias correctas.

**Pendiente.**

- Errores de JSON devuelven 500 con stack trace; deberían ser 400 (ver pendientes en la guía de cambios).
- El renderer ignora las coordenadas y el tamaño de página.

---

## Estado del sistema al 2026-11-25

| Componente | Estado |
|---|---|
| API (`/api/render`) | Funcional para elementos de texto |
| TemplateEngine (resolver `{{ruta.propiedad}}`) | Funcional, con prueba |
| Renderer (QuestPDF, licencia Community) | Funcional; layout en columna, sin posicionamiento |
| Layout engine | Definido, sin uso |
| Domain (Template, TemplateVersion) | Definido, sin uso |
| Application / Persistence | Vacíos |
| Pruebas unitarias | 3 pruebas, todas correctas |

**Stack:** .NET 10, ASP.NET Core con controllers, Swashbuckle 11.0.1, QuestPDF 2026.9.2, xUnit 2.9.3.
**Puertos locales:** http 5176, https 7184.
