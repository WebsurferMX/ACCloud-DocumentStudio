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

`dotnet publish` de la API ejecuta `npm ci` y `npm run build` por sí solo.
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

## Estructura

| Archivo | Qué hace |
|---|---|
| `src/types.ts` | Tipos del JSON de plantilla. **Deben coincidir con `TemplateEngine/Models` (C#).** |
| `src/api.ts` | Cliente de la API y manejo del token |
| `src/model.ts` | Medidas (mm ↔ px), tamaños de página, elementos nuevos, árbol de campos |
| `src/editor/Canvas.tsx` | Lienzo: bandas, mover y redimensionar con el puntero |
| `src/editor/Properties.tsx` | Panel de propiedades (página, banda, elemento) |
| `src/editor/Panels.tsx` | Componentes, bandas, datos, vista previa y versiones |
| `src/editor/useHistory.ts` | Deshacer y rehacer (un arrastre = un paso) |
| `src/dashboard/Dashboard.tsx` | Plantillas y API keys |

Si se agrega un tipo de elemento o una propiedad en C#, hay que reflejarlo en `types.ts`,
`model.ts` (`newElement`), `Canvas.tsx` (dibujo) y `Properties.tsx` (campos).

## Atajos

| Tecla | Acción |
|---|---|
| Ctrl+Z / Ctrl+Y (o Ctrl+Shift+Z) | Deshacer / rehacer |
| Ctrl+S | Guardar versión |
| Ctrl+D | Duplicar el elemento |
| Supr | Eliminar el elemento |
| Flechas | Mover 1 mm (con Shift, 5 mm) |
| Esc | Quitar la selección |
