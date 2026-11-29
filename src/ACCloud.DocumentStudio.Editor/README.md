# Editor visual de DocumentStudio

Aplicación React + TypeScript (Vite) con el diseñador de plantillas y el dashboard.
La API la sirve en `/editor/`; no hay otro servidor.

## Desarrollo

Requisitos: Node 20 o superior y la API corriendo en `http://localhost:5176`.

```
npm install
npm run dev        # http://localhost:5173/editor/ (reenvía /api a la API)
```

Para que la API sirva la versión compilada:

```
npm run build      # verifica tipos y compila en ../ACCloud.DocumentStudio.Api/wwwroot/editor
```

`dotnet publish` de la API ejecuta `npm ci` y `npm run build` por sí solo (también `deploy\publish.ps1`).
Para publicar sin Node: `dotnet publish -p:SkipEditorBuild=true`, con el editor ya compilado.

## Cómo se autentica

- **Dashboard:** se entra con una API key. El editor la cambia por una sesión de
  workspace de 8 horas (`POST /api/v1/editor-sessions`) y **no guarda la key**; el token
  (`dse_…`) vive en `sessionStorage`.
- **Embebido:** la app anfitriona crea una sesión de plantilla con su API key y abre
  `editorUrl` en un iframe. El token llega en el fragmento (`#token=…`), que el
  navegador no envía al servidor; el editor lo quita de la URL al cargar.
- Al guardar, el editor embebido envía al anfitrión
  `postMessage({ type: 'documentstudio:saved', templateId, version })`.

## Pantallas

| Pantalla | Qué tiene |
|---|---|
| **Inicio** | Guía de 4 pasos que se marca sola, galería (CFDI e imágenes) con miniaturas, actividad reciente (`GET /api/v1/jobs`), plantillas recientes y ejemplos de `curl` |
| **Plantillas** | Recursos; inicio rápido (en blanco, galería CFDI, plantilla de imagen, enlace de Canva, Canva .pptx, formato con fondo, importar .json); búsqueda por nombre o ID; acciones en bloque (archivar, exportar, importar); por fila: duplicar, incrustar, archivar y editar |
| **API keys** | Crear, regenerar y revocar |
| **Editor** | Lienzo con bandas, paleta, árbol de campos, propiedades, vista previa con el motor real y versiones |

**Plantillas de imagen** (`definition.kind = "image"`):

- Las propiedades de la página muestran el tamaño en px, con tamaños predefinidos (`IMAGE_PRESETS`) y la salida PDF o PNG.
- La vista previa ofrece "Descargar PNG" en tamaño real (96 dpi).
- Internamente todo sigue en mm: `pxToMm` y `mmToPx` en `model.ts`.

**Galería:**

- Viene de `GET /api/templates/builtin/catalog` (`useCatalog`, una vez por sesión).
- Cada miniatura (`GalleryThumb`) se genera con `POST /api/v1/preview` a 36 dpi, usando la definición y los datos de prueba de la plantilla incluida, y queda en memoria.

**Importar desde Canva:**

- `CanvaImportModal` sube un `.pptx` (multipart).
- `CanvaLinkModal` envía el enlace de vista pública.
- Si hay avisos, `ImportResultModal` los muestra antes de abrir el editor.

**Exportar e importar:** usan un `.json` con `format: "documentstudio-template"` (nombre, descripción, definición y datos de prueba); con varias plantillas es un arreglo. Se hace del lado del cliente con los endpoints de plantillas.

## Estructura

| Archivo | Qué hace |
|---|---|
| `src/types.ts` | Tipos del JSON de plantilla y de las respuestas. **Deben coincidir con `TemplateEngine/Models` y `Contracts` (C#).** |
| `src/api.ts` | Cliente de la API (JSON y multipart) y manejo del token |
| `src/model.ts` | Medidas (mm ↔ px), tamaños de página e imagen, plantillas en blanco, elementos nuevos, árbol de campos |
| `src/editor/Canvas.tsx` | Lienzo: bandas, mover y redimensionar con el puntero |
| `src/editor/Properties.tsx` | Panel de propiedades (página o imagen, banda, elemento) |
| `src/editor/Panels.tsx` | Componentes, bandas, datos, vista previa (PDF y PNG) y versiones |
| `src/editor/useHistory.ts` | Deshacer y rehacer (un arrastre = un paso) |
| `src/dashboard/Dashboard.tsx` | Barra superior, pestañas y API keys |
| `src/dashboard/Home.tsx` | Pestaña Inicio |
| `src/dashboard/Templates.tsx` | Pestaña Plantillas, exportar e importar .json, incrustar |
| `src/dashboard/shared.tsx` | Galería (`useCatalog`, `GalleryThumb`), `NewTemplateModal`, modales de Canva, `StatusBadge`, `CopyBox` y `CodeBlock` |
| `src/ui/Fields.tsx` | Campos de formulario, `Modal` (con variante `wide`) y avisos |

Si se agrega un tipo de elemento o una propiedad en C#, hay que reflejarlo en `types.ts`,
`model.ts` (`newElement`), `Canvas.tsx` (dibujo) y `Properties.tsx` (campos).
Si se agrega una plantilla a la galería, basta con el JSON en `Api/Templates/` y su entrada
en `Api/Templates/Catalog/catalog.json`; el editor la toma del catálogo.

## Atajos

| Tecla | Acción |
|---|---|
| Ctrl+Z / Ctrl+Y (o Ctrl+Shift+Z) | Deshacer / rehacer |
| Ctrl+S | Guardar versión |
| Ctrl+D | Duplicar el elemento |
| Supr | Eliminar el elemento |
| Flechas | Mover 1 mm (con Shift, 5 mm) |
| Esc | Quitar la selección |
