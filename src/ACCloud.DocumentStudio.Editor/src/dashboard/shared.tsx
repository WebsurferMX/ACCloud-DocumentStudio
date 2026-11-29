import { useEffect, useState } from 'react';
import { api, ApiError } from '../api';
import { emptyDefinition, emptyImageDefinition, IMAGE_PRESETS } from '../model';
import type { BuiltInTemplateInfo, ImportedTemplate, TemplateSummary } from '../types';
import { ErrorBanner, Field, Modal } from '../ui/Fields';

export function errorText(e: unknown): string {
  return e instanceof ApiError ? e.message : 'Ocurrió un error inesperado.';
}

export function StatusBadge({ status }: { status: TemplateSummary['status'] }) {
  const labels = { Draft: 'Borrador', Published: 'Publicada', Archived: 'Archivada' };
  return <span className={`badge ${status.toLowerCase()}`}>{labels[status]}</span>;
}

// ---------------- Galería ----------------

let catalogCache: Promise<BuiltInTemplateInfo[]> | null = null;

/** Galería de plantillas incluidas; se pide una vez por sesión del navegador. */
export function useCatalog(): BuiltInTemplateInfo[] | null {
  const [catalog, setCatalog] = useState<BuiltInTemplateInfo[] | null>(null);

  useEffect(() => {
    catalogCache ??= api.catalog().catch((e) => {
      catalogCache = null;
      throw e;
    });
    let alive = true;
    catalogCache.then((c) => alive && setCatalog(c)).catch(() => alive && setCatalog([]));
    return () => {
      alive = false;
    };
  }, []);

  return catalog;
}

/** "1080 × 1080 px" para imágenes; "Carta", "A4"… o mm para documentos. */
export function sizeLabel(info: Pick<BuiltInTemplateInfo, 'kind' | 'widthMm' | 'heightMm' | 'widthPx' | 'heightPx'>): string {
  if (info.kind === 'image' && info.widthPx && info.heightPx) return `${info.widthPx} × ${info.heightPx} px`;
  const w = Math.round(info.widthMm * 10) / 10;
  const h = Math.round(info.heightMm * 10) / 10;
  const named: Record<string, string> = { '215.9x279.4': 'Carta', '215.9x355.6': 'Oficio', '210x297': 'A4', '148x210': 'A5' };
  const key = `${Math.min(w, h)}x${Math.max(w, h)}`;
  return named[key] ? `${named[key]}${w > h ? ' horizontal' : ''}` : `${w} × ${h} mm`;
}

const thumbCache = new Map<string, Promise<string>>();

/** Miniatura generada con el motor real y los datos de prueba de la plantilla incluida. */
export function GalleryThumb({ name, label }: { name: string; label: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let promise = thumbCache.get(name);
    if (!promise) {
      promise = Promise.all([api.builtInDefinition(name), api.builtInSample(name)])
        .then(([definition, sample]) => api.preview(definition, sample ?? {}, 1, 36))
        .then((result) => result.url);
      promise.catch(() => thumbCache.delete(name));
      thumbCache.set(name, promise);
    }
    let alive = true;
    promise.then((u) => alive && setUrl(u)).catch(() => alive && setFailed(true));
    return () => {
      alive = false;
    };
  }, [name]);

  return (
    <span className="thumb">
      {url ? <img src={url} alt={`Vista previa de ${label}`} /> : <span className="muted small">{failed ? 'Sin vista previa' : 'Generando…'}</span>}
    </span>
  );
}

// ---------------- Nueva plantilla ----------------

export type GalleryCategory = 'all' | 'Documentos' | 'CFDI' | 'Imagen';

const BLANK_DOCUMENT = 'blank';
const BLANK_IMAGE = 'blank-image';

export function NewTemplateModal({
  onClose,
  onCreated,
  initialStart = BLANK_DOCUMENT,
  initialCategory = 'all',
  hint
}: {
  onClose: () => void;
  onCreated: (id: string) => void;
  /** 'blank', 'blank-image', el nombre de una plantilla incluida o 'first' (la primera de la categoría). */
  initialStart?: string;
  initialCategory?: GalleryCategory;
  hint?: string;
}) {
  const catalog = useCatalog();
  const [category, setCategory] = useState<GalleryCategory>(initialCategory);
  const [start, setStart] = useState(initialStart === 'first' ? '' : initialStart);
  const [name, setName] = useState('');
  const [autoName, setAutoName] = useState('');
  const [preset, setPreset] = useState(0);
  const [customSize, setCustomSize] = useState({ width: 1080, height: 1080 });
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const blanks = [
    { name: BLANK_DOCUMENT, label: 'Documento en blanco', category: 'Documentos', description: 'Carta, con encabezado y cuerpo. Salida PDF.' },
    { name: BLANK_IMAGE, label: 'Imagen en blanco', category: 'Imagen', description: 'Elige el tamaño en píxeles. Salida PNG.' }
  ];
  const builtIns = catalog ?? [];
  const visibleBuiltIns = builtIns.filter((b) => category === 'all' || b.category === category);
  const visibleBlanks = blanks.filter((b) => category === 'all' || b.category === category);

  // 'first': la primera plantilla de la categoría inicial, cuando llegue la galería.
  useEffect(() => {
    if (initialStart === 'first' && catalog && !start) {
      const first = catalog.find((b) => initialCategory === 'all' || b.category === initialCategory);
      choose(first?.name ?? BLANK_DOCUMENT, first?.label ?? 'Documento en blanco');
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [catalog]);

  const choose = (value: string, label: string) => {
    setStart(value);
    // El nombre sigue a la selección mientras el usuario no lo haya cambiado.
    if (!name.trim() || name === autoName) {
      setName(label);
      setAutoName(label);
    }
  };

  const imageSize = preset === -1 ? customSize : IMAGE_PRESETS[preset];
  const validSize = imageSize.width >= 16 && imageSize.height >= 16 && imageSize.width <= 8000 && imageSize.height <= 8000;

  const create = async () => {
    setBusy(true);
    setError(null);
    try {
      const created =
        start === BLANK_DOCUMENT
          ? await api.templates.create(name.trim(), emptyDefinition(), { titulo: 'Documento de prueba' })
          : start === BLANK_IMAGE
            ? await api.templates.create(name.trim(), emptyImageDefinition(imageSize.width, imageSize.height), { titulo: 'Imagen de prueba' })
            : await api.templates.fromBuiltIn(start, name.trim());
      onCreated(created.id);
    } catch (e) {
      setError(errorText(e));
      setBusy(false);
    }
  };

  const categories: { key: GalleryCategory; label: string }[] = [
    { key: 'all', label: 'Todas' },
    { key: 'Documentos', label: 'Documentos' },
    { key: 'CFDI', label: 'CFDI' },
    { key: 'Imagen', label: 'Imagen' }
  ];

  return (
    <Modal
      title="Nueva plantilla"
      wide
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cancelar
          </button>
          <button
            type="button"
            className="primary"
            onClick={create}
            disabled={busy || !name.trim() || !start || (start === BLANK_IMAGE && !validSize)}
          >
            {busy ? 'Creando…' : 'Crear y abrir'}
          </button>
        </>
      }
    >
      {hint && <p className="banner info">{hint}</p>}
      <Field label="Nombre">
        <input type="text" value={name} onChange={(e) => setName(e.target.value)} autoFocus maxLength={200} placeholder="Elige un punto de partida o escribe un nombre" />
      </Field>

      <div className="gallery-filter" role="tablist" aria-label="Categoría">
        <span className="field-label">Empezar con</span>
        {categories.map((c) => (
          <button
            key={c.key}
            type="button"
            role="tab"
            aria-selected={category === c.key}
            className={`chip ${category === c.key ? 'active' : ''}`}
            onClick={() => setCategory(c.key)}
          >
            {c.label}
          </button>
        ))}
      </div>

      <div className="template-picker">
        {visibleBlanks.map((b) => (
          <button
            key={b.name}
            type="button"
            className={`pick-card ${start === b.name ? 'selected' : ''}`}
            onClick={() => choose(b.name, b.label)}
            aria-pressed={start === b.name}
          >
            <span className={`thumb blank ${b.name === BLANK_IMAGE ? 'image' : ''}`} aria-hidden="true">
              +
            </span>
            <span className="pick-body">
              <strong>{b.label}</strong>
              <span className="muted small">{b.description}</span>
            </span>
          </button>
        ))}
        {catalog === null && <p className="muted small">Cargando la galería…</p>}
        {visibleBuiltIns.map((b) => (
          <button
            key={b.name}
            type="button"
            className={`pick-card ${start === b.name ? 'selected' : ''}`}
            onClick={() => choose(b.name, b.label)}
            aria-pressed={start === b.name}
          >
            <GalleryThumb name={b.name} label={b.label} />
            <span className="pick-body">
              <span className="pick-title">
                <strong>{b.label}</strong>
                <span className="size-tag">{sizeLabel(b)}</span>
              </span>
              {b.description && <span className="muted small">{b.description}</span>}
            </span>
          </button>
        ))}
      </div>

      {start === BLANK_IMAGE && (
        <div className="image-size card">
          <Field label="Tamaño de la imagen">
            <select value={preset} onChange={(e) => setPreset(Number(e.target.value))}>
              {IMAGE_PRESETS.map((p, i) => (
                <option key={p.label} value={i}>
                  {p.label} — {p.width} × {p.height} px
                </option>
              ))}
              <option value={-1}>Personalizado</option>
            </select>
          </Field>
          {preset === -1 && (
            <div className="grid-2">
              <Field label="Ancho (px)">
                <input type="number" min={16} max={8000} value={customSize.width} onChange={(e) => setCustomSize({ ...customSize, width: Number(e.target.value) })} />
              </Field>
              <Field label="Alto (px)">
                <input type="number" min={16} max={8000} value={customSize.height} onChange={(e) => setCustomSize({ ...customSize, height: Number(e.target.value) })} />
              </Field>
            </div>
          )}
          {!validSize && <p className="danger-text small">El tamaño debe estar entre 16 y 8000 px por lado.</p>}
        </div>
      )}
      <ErrorBanner message={error} />
    </Modal>
  );
}

// ---------------- Importar desde Canva ----------------

export function CanvaImportModal({ onClose, onOpen }: { onClose: () => void; onOpen: (id: string) => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [name, setName] = useState('');
  const [kind, setKind] = useState<'image' | 'document'>('image');
  const [slide, setSlide] = useState(1);
  const [bindTexts, setBindTexts] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ImportedTemplate | null>(null);

  const pick = (selected: File | null) => {
    setFile(selected);
    setError(null);
    if (selected && !name.trim()) setName(selected.name.replace(/\.pptx$/i, ''));
    if (selected && !/\.pptx$/i.test(selected.name)) setError('Elige un archivo PowerPoint (.pptx).');
  };

  const submit = async () => {
    if (!file) return;
    setBusy(true);
    setError(null);
    try {
      const imported = await api.importPptx(file, { name: name.trim(), kind, slide, bindTexts });
      if (imported.warnings.length === 0) {
        onOpen(imported.template.id);
        return;
      }
      setResult(imported);
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  if (result) return <ImportResultModal result={result} onClose={onClose} onOpen={onOpen} />;

  return (
    <Modal
      title="Importar desde Canva (.pptx)"
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cancelar
          </button>
          <button type="button" className="primary" onClick={submit} disabled={busy || !file || !name.trim() || !!error}>
            {busy ? 'Importando…' : 'Importar'}
          </button>
        </>
      }
    >
      <p className="muted">
        Sube tu diseño de Canva descargado como <strong>PowerPoint (.pptx)</strong>. Los textos, imágenes, formas y el fondo se
        convierten en elementos editables.
      </p>
      <details className="howto">
        <summary>Cómo descargar el diseño de Canva como PowerPoint</summary>
        <ol>
          <li>Abre el diseño en Canva.</li>
          <li>
            Haz clic en <strong>Compartir</strong> → <strong>Descargar</strong>.
          </li>
          <li>
            En <strong>Tipo de archivo</strong>, elige <strong>Microsoft PowerPoint</strong>.
          </li>
          <li>
            Haz clic en <strong>Descargar</strong> y sube aquí el archivo <code>.pptx</code>.
          </li>
        </ol>
      </details>

      <Field label="Archivo de Canva (.pptx)">
        <input type="file" accept=".pptx,application/vnd.openxmlformats-officedocument.presentationml.presentation" onChange={(e) => pick(e.target.files?.[0] ?? null)} />
      </Field>
      <Field label="Nombre de la plantilla">
        <input type="text" value={name} onChange={(e) => setName(e.target.value)} maxLength={200} />
      </Field>
      <div className="grid-2">
        <Field label="Tipo de plantilla">
          <select value={kind} onChange={(e) => setKind(e.target.value as 'image' | 'document')}>
            <option value="image">Imagen (PNG)</option>
            <option value="document">Documento (PDF)</option>
          </select>
        </Field>
        <Field label="Página del diseño">
          <input type="number" min={1} value={slide} onChange={(e) => setSlide(Math.max(1, Number(e.target.value) || 1))} />
        </Field>
      </div>
      <label className="check">
        <input type="checkbox" checked={bindTexts} onChange={(e) => setBindTexts(e.target.checked)} />
        <span>
          Convertir cada texto en un campo de datos
          <span className="muted small"> (por ejemplo <code>{'{{data.titulo}}'}</code>), con el texto original como dato de prueba</span>
        </span>
      </label>
      <ErrorBanner message={error} />
    </Modal>
  );
}

/** Avisos de la importación y botón para abrir la plantilla creada. */
function ImportResultModal({ result, onClose, onOpen }: { result: ImportedTemplate; onClose: () => void; onOpen: (id: string) => void }) {
  return (
    <Modal
      title="Diseño importado"
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cerrar
          </button>
          <button type="button" className="primary" onClick={() => onOpen(result.template.id)}>
            Abrir en el editor
          </button>
        </>
      }
    >
      <p>
        Se creó <strong>{result.template.name}</strong> como borrador. Revisa estos puntos en el editor:
      </p>
      <ul className="warning-list">
        {result.warnings.map((w) => (
          <li key={w}>{w}</li>
        ))}
      </ul>
    </Modal>
  );
}

const CANVA_LINK = /^https:\/\/(www\.)?canva\.(com\/design\/[\w-]+\/[\w-]+|link\/[\w-]+)/i;

export function CanvaLinkModal({ onClose, onOpen }: { onClose: () => void; onOpen: (id: string) => void }) {
  const [url, setUrl] = useState('');
  const [name, setName] = useState('');
  const [kind, setKind] = useState<'image' | 'document'>('image');
  const [page, setPage] = useState(1);
  const [bindTexts, setBindTexts] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ImportedTemplate | null>(null);

  const valid = CANVA_LINK.test(url.trim());

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      const imported = await api.importCanvaLink({ url: url.trim(), name: name.trim() || undefined, kind, page, bindTexts });
      if (imported.warnings.length === 0) {
        onOpen(imported.template.id);
        return;
      }
      setResult(imported);
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  if (result) return <ImportResultModal result={result} onClose={onClose} onOpen={onOpen} />;

  return (
    <Modal
      title="Importar desde un enlace de Canva"
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cancelar
          </button>
          <button type="button" className="primary" onClick={submit} disabled={busy || !valid}>
            {busy ? 'Importando…' : 'Importar'}
          </button>
        </>
      }
    >
      <p className="muted">
        Pega el <strong>enlace de vista pública</strong> de tu diseño. Debe verse así: <code>https://www.canva.link/…</code> o{' '}
        <code>https://www.canva.com/design/…/view</code>.
      </p>
      <details className="howto">
        <summary>Cómo obtener el enlace de vista pública</summary>
        <ol>
          <li>Abre el diseño en Canva.</li>
          <li>
            Haz clic en <strong>Compartir</strong> → <strong>Más</strong> (…) → <strong>Enlace de vista pública</strong>.
          </li>
          <li>
            Haz clic en <strong>Crear enlace de vista pública</strong> y luego en <strong>Copiar</strong>.
          </li>
        </ol>
        <p className="muted small">
          También sirve el enlace de la barra de direcciones si el diseño tiene activado “Cualquier persona con el enlace”.
        </p>
      </details>

      <Field label="Enlace de Canva">
        <input type="url" value={url} onChange={(e) => setUrl(e.target.value)} placeholder="https://www.canva.link/…" autoFocus />
      </Field>
      {url.trim() && !valid && <p className="danger-text small">Ese no parece un enlace de diseño de Canva.</p>}
      <Field label="Nombre de la plantilla" hint="Si lo dejas vacío, se usa el título del diseño en Canva.">
        <input type="text" value={name} onChange={(e) => setName(e.target.value)} maxLength={200} />
      </Field>
      <div className="grid-2">
        <Field label="Tipo de plantilla">
          <select value={kind} onChange={(e) => setKind(e.target.value as 'image' | 'document')}>
            <option value="image">Imagen (PNG)</option>
            <option value="document">Documento (PDF)</option>
          </select>
        </Field>
        <Field label="Página del diseño">
          <input type="number" min={1} value={page} onChange={(e) => setPage(Math.max(1, Number(e.target.value) || 1))} />
        </Field>
      </div>
      <label className="check">
        <input type="checkbox" checked={bindTexts} onChange={(e) => setBindTexts(e.target.checked)} />
        <span>
          Convertir cada texto en un campo de datos
          <span className="muted small"> (por ejemplo <code>{'{{data.titulo}}'}</code>)</span>
        </span>
      </label>
      <p className="banner warning small">
        El enlace de vista pública es una función oficial de Canva, pero Canva no publica el formato de los datos del diseño: DocumentStudio
        lee los que trae su página. Si Canva cambia ese formato, esta importación puede dejar de funcionar mientras se adapta. La vía
        estable es descargar el diseño como PowerPoint e importarlo con “Importar desde Canva (.pptx)”.
      </p>
      <ErrorBanner message={error} />
    </Modal>
  );
}

// ---------------- Copiar ----------------

async function copyText(value: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(value);
    return true;
  } catch {
    // Sin permiso de portapapeles: el texto se puede seleccionar a mano.
    return false;
  }
}

export function CopyBox({ value }: { value: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    if (await copyText(value)) {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    }
  };

  return (
    <span className="copy-box">
      <input type="text" className="mono" readOnly value={value} onFocus={(e) => e.target.select()} />
      <button type="button" onClick={copy}>
        {copied ? 'Copiado' : 'Copiar'}
      </button>
    </span>
  );
}

/** Bloque de código de varias líneas con botón para copiar. */
export function CodeBlock({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    if (await copyText(value)) {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    }
  };

  return (
    <div className="code-block">
      <div className="code-block-head">
        <span className="muted small">{label}</span>
        <button type="button" onClick={copy}>
          {copied ? 'Copiado' : 'Copiar'}
        </button>
      </div>
      <pre className="mono">{value}</pre>
    </div>
  );
}
