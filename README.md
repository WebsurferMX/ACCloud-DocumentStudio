# ACCloud DocumentStudio

Servicio para diseñar plantillas y generar documentos **PDF** e imágenes **PNG** a partir de datos JSON o de **XML CFDI 4.0**. Incluye un editor visual y un dashboard en `/editor/`, una API REST con API keys, y una galería de plantillas. Se puede importar un diseño de **Canva**.

Versión actual: **0.10.0**. Qué cambió en cada versión: [docs/GUIA-DE-CAMBIOS.md](docs/GUIA-DE-CAMBIOS.md).

---

## Contenido

1. [Qué incluye](#qué-incluye)
2. [Proyectos de la solución](#proyectos-de-la-solución)
3. [Desarrollo local](#desarrollo-local)
4. [Publicar como servicio de Windows](#publicar-como-servicio-de-windows)
5. [Claves y acceso](#claves-y-acceso)
6. [Uso del dashboard](#uso-del-dashboard)
7. [Plantillas](#plantillas)
8. [Importar desde Canva](#importar-desde-canva)
9. [Generar documentos con la API](#generar-documentos-con-la-api)
10. [CFDI](#cfdi)
11. [Configuración](#configuración)
12. [Pruebas](#pruebas)
13. [Documentación](#documentación)

---

## Qué incluye

| Área | Funciones |
|---|---|
| **Motor** | Secciones (encabezado, cuerpo con renglones repetidos y pie), expresiones `{{data.…}}`, textos, imágenes, líneas, rectángulos, QR y códigos de barras. Fondo de imagen o PDF para formatos oficiales |
| **Salida** | PDF (contraseña, permisos, marca de agua, unión de documentos y XML adjunto) y PNG |
| **Plantillas** | Guardadas en PostgreSQL con versiones, publicación, restauración, exportación e importación en JSON |
| **Tipos** | **Documento** (PDF, tamaños carta, oficio, A4 y A5) e **imagen** (PNG medido en píxeles) |
| **Galería** | 5 plantillas CFDI (factura, nota de crédito, pago, nómina y traslado) y 5 de imagen (post, historia, banner, certificado y tarjeta de regalo) |
| **Canva** | Importación por archivo PowerPoint (.pptx) o por enlace de vista pública |
| **Entrega** | Archivo directo, URL firmada con vencimiento, o trabajo asíncrono con webhook firmado |
| **Cuentas** | Workspaces y API keys, y sesiones del editor de corta duración, también embebible en otra aplicación |

---

## Proyectos de la solución

`ACCloud.DocumentStudio.slnx` (.NET 10):

| Proyecto | Responsabilidad |
|---|---|
| `src/…Api` | API REST (controllers), seguridad, plantillas incluidas (`Templates/`) y hospedaje del editor (`wwwroot/editor`) |
| `src/…Application` | Casos de uso: documentos, plantillas, trabajos, cuentas e importadores (interfaces) |
| `src/…Domain` | Entidades y reglas (plantilla, versión, trabajo, workspace, API key) |
| `src/…Persistence` | EF Core + PostgreSQL (esquema `document_studio`) y migraciones |
| `src/…Infrastructure` | Archivos, cola de trabajos, webhooks, protección SSRF e importadores de Canva y PowerPoint |
| `src/…TemplateEngine` | Modelo de plantilla, expresiones, compilador y convertidor CFDI → JSON |
| `src/…Renderer` | Dibujo con QuestPDF (PDF y PNG) y operaciones PDF |
| `src/…Rendering.Abstractions` | Contratos entre el motor y el renderer |
| `src/…Contracts` | DTOs de la API |
| `src/ACCloud.DocumentStudio.Editor` | Editor y dashboard (React + TypeScript + Vite). Ver su [README](src/ACCloud.DocumentStudio.Editor/README.md) |
| `tests/…UnitTests` | Pruebas unitarias y de integración (xUnit) |

---

## Desarrollo local

**Requisitos:** .NET 10 SDK, PostgreSQL 18 y Node 20 o superior (para el editor).

1. **Cadena de conexión y claves** (user-secrets de la API):

   ```powershell
   cd src\ACCloud.DocumentStudio.Api
   dotnet user-secrets set "ConnectionStrings:DocumentStudio" "Host=localhost;Port=5432;Database=documentstudio;Username=postgres;Password=…"
   dotnet user-secrets set "Admin:ApiKey" "una-clave-larga-de-administrador"
   ```

   En desarrollo (`appsettings.Development.json`), las migraciones se aplican al iniciar, y los webhooks e imágenes pueden apuntar a la red local.

2. **Ejecutar la API:**

   ```powershell
   dotnet run --project src\ACCloud.DocumentStudio.Api
   ```

   La API queda en `http://localhost:5176`, Swagger en `/swagger` y el editor en `/editor/` (la versión compilada).

3. **Editor con recarga en caliente** (opcional):

   ```powershell
   cd src\ACCloud.DocumentStudio.Editor
   npm install
   npm run dev      # http://localhost:5173/editor/ (reenvía /api a la API)
   ```

4. **Primer workspace:** ver [Claves y acceso](#claves-y-acceso).

5. **Ejemplos de peticiones** listos para usar: [`src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http`](src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http) (VS Code con REST Client o Visual Studio).

---

## Publicar como servicio de Windows

Los scripts están en [`deploy/`](deploy/). La instalación queda en `C:\ACCloud\DocumentStudio` y escucha en `http://localhost:8080`.

```powershell
# 1. Publicar (la primera vez crea appsettings.Production.json con claves aleatorias)
.\deploy\publish.ps1 -ConnectionString "Host=localhost;Port=5432;Database=documentstudio_prod;Username=documentstudio_app;Password=…"

# 2. Instalar el servicio (una sola vez, PowerShell como administrador)
.\deploy\install-service.ps1
```

`publish.ps1`:

- Compila en Release, incluido el editor, y copia todo a `C:\ACCloud\DocumentStudio\app`.
- Aplica las migraciones con `efbundle.exe`.
- La configuración de producción solo se crea la primera vez. Las siguientes publicaciones no la tocan, así que las claves, URLs y sesiones emitidas siguen valiendo.

`install-service.ps1`:

- Crea el servicio **ACCloud.DocumentStudio**, con inicio automático, cuenta `LocalService` y reinicio si falla.
- Limita quién puede leer la configuración y la carpeta `secrets`.

**Para actualizar:** ejecuta otra vez `.\deploy\publish.ps1`, **en PowerShell como administrador**: el script detiene y arranca el servicio.

> Si falla con *"The process cannot access the file … because it is being used by another process"*, hay otra copia de la API ejecutándose desde `C:\ACCloud\DocumentStudio\app`, por ejemplo una prueba manual con `--urls`. Detenla (`Stop-Process -Id …`) y vuelve a publicar.

**Para desinstalar:** `.\deploy\uninstall-service.ps1`, como administrador.

En el servidor:

| Ruta | Qué es |
|---|---|
| `/` | Responde 401: no hay página en la raíz |
| `/editor/` | Dashboard y editor |
| `/swagger` | Referencia de la API |

---

## Claves y acceso

Hay dos tipos de clave:

| Clave | Header | Para qué |
|---|---|---|
| **Administrador** (`Admin:ApiKey`) | `X-Admin-Key` | Solo `/api/admin/*`: crear workspaces y emitir sus keys. **No sirve para entrar al editor** |
| **Workspace** (`dsk_…`) | `X-API-Key` | Toda la API y el login del dashboard |

En producción, la clave de administrador está en `C:\ACCloud\DocumentStudio\app\appsettings.Production.json` (`Admin.ApiKey`), un archivo que solo pueden leer los administradores.

**Crear un workspace y su primera key** (PowerShell como administrador):

```powershell
$cfg = Get-Content 'C:\ACCloud\DocumentStudio\app\appsettings.Production.json' -Raw | ConvertFrom-Json
$r = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/api/admin/workspaces' `
  -Headers @{ 'X-Admin-Key' = $cfg.Admin.ApiKey } `
  -ContentType 'application/json' -Body '{"name":"Mi empresa","apiKeyName":"Principal"}'
$r.apiKey | Format-List
```

La key completa aparece **solo en esa respuesta**, así que guárdala. Si se pierde, emite otra con `POST /api/admin/workspaces/{id}/api-keys` o desde el dashboard (API keys → Regenerar).

---

## Uso del dashboard

Abre `http://localhost:8080/editor/` y entra con una **key de workspace**. Se cambia por una sesión de 8 horas y no se guarda en el navegador.

### Inicio

- **Guía de inicio:** crear → diseñar → publicar → generar. Los pasos se marcan solos.
- **Galería:** plantillas CFDI e imagen con miniatura. Un clic crea una copia y la abre en el editor.
- **Actividad reciente:** trabajos asíncronos, con su estado y el enlace al archivo. Al lado, las plantillas recientes.
- **Integración por API:** acceso a las API keys, a Swagger y ejemplos de `curl` para copiar.

### Plantillas

- **Recursos:** enlaces rápidos.
- **Inicio rápido:**
  - Plantilla en blanco.
  - Desde la galería CFDI.
  - Plantilla de imagen.
  - Enlace de Canva.
  - Importar desde Canva (.pptx).
  - Formato oficial con fondo.
  - Importar plantilla (.json).
- **Búsqueda** por nombre, descripción o ID, con opción de ver las archivadas.
- **Acciones en bloque** sobre las plantillas seleccionadas: Archivar, Exportar (.json), Importar y Actualizar.
- **Por plantilla:** Duplicar, Incrustar (enlace o iframe del editor limitado a esa plantilla), Archivar y Editar.

### API keys

Crear, regenerar y revocar keys. Revocar una key también cierra las sesiones del editor abiertas con ella.

### Editor

- **Lienzo** con bandas: encabezado, secciones y pie. Paleta de elementos, árbol de campos de los datos de prueba, deshacer y rehacer.
- **Propiedades de la página** (sin nada seleccionado): salida Documento (PDF) o Imagen (PNG), tamaño (carta, A4… o px en las de imagen), márgenes y fondo.
- **Vista previa** con el motor real: "Abrir PDF", y "Descargar PNG" en las plantillas de imagen.
- **Versiones:** cada guardado crea una versión. Se publica la que usará la API y se puede restaurar cualquiera.
- **Atajos:** Ctrl+S guarda, Ctrl+Z / Ctrl+Y deshacen y rehacen, Ctrl+D duplica, Supr elimina, flechas mueven 1 mm (5 mm con Shift).

---

## Plantillas

Una plantilla es un JSON (`TemplateDefinition`) con página, secciones y elementos. Las **medidas están en mm** y las **fuentes en pt**.

```json
{
  "kind": "document",
  "page": { "size": "letter", "margin": { "top": 10, "right": 10, "bottom": 10, "left": 10 } },
  "header": { "height": 14, "elements": [ { "type": "text", "x": 0, "y": 0, "width": 120, "height": 8, "value": "Pedido {{data.pedido}}", "bold": true } ] },
  "sections": [ { "height": 7, "dataSource": "data.items", "elements": [ { "type": "text", "x": 0, "y": 0, "width": 100, "height": 6, "value": "{{row.descripcion}}" } ] } ]
}
```

- **Elementos:** `text`, `image`, `line`, `rect`, `qr` y `barcode` (code128, code39, ean13, ean8, upca, pdf417, datamatrix).
- **Expresiones:**
  - Rutas: `{{data.cliente.nombre}}`, `{{row.importe}}` dentro de una sección repetida.
  - Funciones: `formatCurrency`, `formatNumber`, `formatDate`, `upper`, `lower`, `trim`, `concat`, `left`, `right`, `if`, `ifnull`, `count`, `sum`, `importeConLetra`.
  - Comparaciones: `eq`, `ne`, `gt`, `gte`, `lt`, `lte`, `and`, `or`, `not`.
- **Mostrar u ocultar:** `visibleIf` en elementos y secciones.
- **Plantillas de imagen** (`"kind": "image"`):
  - Una sola página medida en píxeles a 96 dpi: 1 px = 0.2646 mm, así que 1080 px = 285.75 mm.
  - Sin márgenes.
  - La API las entrega en **PNG** cuando no se indica formato, con el tamaño exacto en píxeles. Con `"dpi": 192`, al doble de resolución.
- **Fuentes:** la predeterminada (Lato) y las instaladas en Windows (Arial, Times New Roman, Courier New…). Una fuente que no está instalada se reemplaza por la predeterminada.

---

## Importar desde Canva

Hay dos vías. En las dos, textos, imágenes, formas y fondo se convierten en elementos editables. Opcionalmente, cada texto se vuelve un campo de datos (`{{data.titulo}}`) con el texto original como dato de prueba.

| Vía | Cómo | Estabilidad |
|---|---|---|
| **Archivo PowerPoint** | En Canva: Compartir → Descargar → Microsoft PowerPoint. En DocumentStudio: Plantillas → **Importar desde Canva (.pptx)**, o `POST /api/v1/templates/import/pptx` (multipart) | Estable: formato documentado |
| **Enlace de vista pública** | En Canva: Compartir → nivel de acceso "Cualquier persona con el enlace" → **Ver** → Copiar el enlace (`https://canva.link/…`). En DocumentStudio: Plantillas → **Enlace de Canva**, o `POST /api/v1/templates/import/canva-link` | El enlace es oficial de Canva, pero el formato de los datos de su página no está documentado: si Canva lo cambia, esta vía puede fallar hasta adaptarla |

- **Basta con el acceso "Ver".** No compartas el diseño con "Ver y editar".
- **Lo que no se puede representar se aproxima y se avisa al importar:**
  - Rotación.
  - Transparencia.
  - Volteo.
  - Recortes de imagen.
  - Degradados.
  - Formas complejas.
  - Ilustraciones SVG.
  - Tablas y gráficas.
- **Las fuentes de Canva** (por ejemplo Atteron o Gistesy) no se descargan, porque su licencia es para usarse dentro de Canva. Se dibujan con la fuente predeterminada. Las fuentes libres (por ejemplo Montserrat) se pueden instalar en Windows y se usarán.

---

## Generar documentos con la API

Todas las peticiones llevan `X-API-Key: dsk_…`.

| Método | Ruta | Qué hace |
|---|---|---|
| POST | `/api/v1/documents` | Genera con una plantilla guardada. Por defecto usa la versión publicada y sus datos de prueba si no se envía `data` |
| POST | `/api/v1/documents/async` | Igual, en segundo plano: responde 202 y avisa al `webhookUrl` |
| POST | `/api/v1/documents/merge` (y `/merge/async`) | Une plantillas y PDFs existentes (base64) en un PDF |
| GET | `/api/v1/jobs` y `/api/v1/jobs/{id}` | Trabajos recientes y estado de un trabajo (con la URL del archivo) |
| POST | `/api/render` y `/api/render/preview` | Genera con la plantilla en la petición, sin guardarla |
| POST | `/api/cfdi/render` | PDF de un XML CFDI (ver [CFDI](#cfdi)) |
| GET/POST/PUT/DELETE | `/api/v1/templates…` | Plantillas, versiones, publicar, restaurar, `from-builtin` e importaciones |
| GET | `/api/templates/builtin/catalog` | Galería con categoría, tipo y tamaño |

**Opciones de salida** de `POST /api/v1/documents`:

- `format`: `pdf` o `png`. Sin indicarlo: PNG en plantillas de imagen y PDF en las demás.
- `output`: `file` (por defecto) o `url` (URL firmada; `expiration` en minutos).
- `password`, `permissions` y `watermark` (solo PDF).
- `page` y `dpi` (solo PNG).
- `fileName`.

```bash
curl -X POST "http://localhost:8080/api/v1/documents" \
  -H "X-API-Key: dsk_…" -H "Content-Type: application/json" \
  -d '{"templateId":"…","data":{"pedido":"A-101"}}' -o documento.pdf
```

En PowerShell usa `curl.exe` y cambia la `\` del final de cada línea por `` ` ``. Más ejemplos en el [archivo .http](src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http) y en Swagger.

**Webhook:** se firma con HMAC-SHA256 (`Webhooks:SigningKey`), con hasta 3 intentos. Por seguridad no se envía a IPs internas, salvo que se active `Webhooks:AllowPrivateNetworks`.

---

## CFDI

- **`POST /api/cfdi/render`:**
  - Recibe el XML CFDI 4.0, directo (`Content-Type: application/xml`) o en JSON (`{"xml": "…"}`).
  - Elige la plantilla por tipo de comprobante: `I` factura, `E` nota de crédito, `P` pago, `N` nómina y `T` traslado.
  - Se puede forzar otra plantilla con `templateId`, `templateName` o `template`.
  - `attachXml=true` incrusta el XML en el PDF.
- **`POST /api/cfdi/data`:** devuelve el JSON que reciben las plantillas, útil para diseñar una propia. Incluye emisor, receptor, conceptos, impuestos, timbre, QR del SAT, cadena original y los complementos Pagos 2.0 y Nómina 1.2.

```bash
curl -X POST "http://localhost:8080/api/cfdi/render?attachXml=true" \
  -H "X-API-Key: dsk_…" -H "Content-Type: application/xml" \
  --data-binary @factura.xml -o factura.pdf
```

---

## Configuración

Las claves principales están en `appsettings.json`. En producción se definen en `appsettings.Production.json`.

| Sección | Claves | Notas |
|---|---|---|
| `ConnectionStrings` | `DocumentStudio` | PostgreSQL |
| `Database` | `MigrateOnStartup` | `true` solo en desarrollo |
| `Storage` | `Provider` (`postgres` o `local`), `SigningKey`, `PublicBaseUrl`, `DefaultExpirationMinutes`, `MaxExpirationMinutes` | Archivos generados y URLs firmadas |
| `Jobs` | `Concurrency`, `QueueCapacity`, `PollIntervalSeconds`, `LeaseMinutes`, `MaxAttempts`, `RetentionDays` | Cola durable en PostgreSQL |
| `Webhooks` | `SigningKey`, `TimeoutSeconds`, `MaxAttempts`, `RetryDelaysSeconds`, `AllowPrivateNetworks` | |
| `Images` | `AllowPrivateNetworks` | Imágenes y fondos por URL (protección SSRF) |
| `Admin` | `ApiKey` | Header `X-Admin-Key` |
| `Editor` | `SigningKey`, `DefaultSessionMinutes`, `MaxSessionMinutes`, `AllowedFrameAncestors` | Sesiones e incrustación en iframe |
| `RateLimiting` | `AnonymousPerMinute` | Límite para peticiones sin key válida |

---

## Pruebas

```powershell
dotnet test ACCloud.DocumentStudio.slnx
```

- **Unitarias:** motor, renderer, CFDI, importadores y cola.
- **De integración con PostgreSQL:** usan una base de prueba con la cadena de `DOCUMENTSTUDIO_TEST_CONNECTION` o de los user-secrets de la API. Sin base configurada se omiten.
- **Editor:** `npm run build` en `src/ACCloud.DocumentStudio.Editor` verifica los tipos (`tsc`) y compila.

---

## Documentación

| Documento | Para qué |
|---|---|
| [docs/GUIA-DE-CAMBIOS.md](docs/GUIA-DE-CAMBIOS.md) | Cambios por versión, con lo que hay que hacer en cada caso, y pendientes conocidos |
| [docs/BITACORA.md](docs/BITACORA.md) | Registro técnico: diagnósticos, decisiones y verificaciones |
| [docs/ANALISIS-Y-ROADMAP.md](docs/ANALISIS-Y-ROADMAP.md) | Análisis del producto de referencia y hoja de ruta por fases |
| [src/ACCloud.DocumentStudio.Editor/README.md](src/ACCloud.DocumentStudio.Editor/README.md) | Desarrollo del editor y dashboard |
| [ACCloud.DocumentStudio.Api.http](src/ACCloud.DocumentStudio.Api/ACCloud.DocumentStudio.Api.http) | Ejemplos de todas las peticiones |
| `/swagger` | Referencia interactiva de la API |
