import { useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../api';
import {
  bandKeys,
  bandLabel,
  dataSourcePath,
  ELEMENT_LABELS,
  emptySection,
  fieldTree,
  IMAGE_DPI,
  isImage,
  type BandKey,
  type FieldNode,
  type Selection
} from '../model';
import type { ElementType, TemplateDefinition, TemplateVersionSummary } from '../types';
import { ErrorBanner, formatDate } from '../ui/Fields';
import { PALETTE_MIME } from './Canvas';
import { addSection, moveSection } from './ops';

// ---------------- Componentes y secciones ----------------

const PALETTE: { type: ElementType; icon: string }[] = [
  { type: 'text', icon: 'T' },
  { type: 'image', icon: '▧' },
  { type: 'line', icon: '─' },
  { type: 'rect', icon: '▢' },
  { type: 'qr', icon: '▦' },
  { type: 'barcode', icon: '║▌' }
];

export function DesignPanel(props: {
  definition: TemplateDefinition;
  selection: Selection | null;
  onAdd: (type: ElementType) => void;
  onCommit: (definition: TemplateDefinition) => void;
  onSelect: (selection: Selection | null) => void;
}) {
  const { definition, selection, onAdd, onCommit, onSelect } = props;

  return (
    <div className="pad">
      <h4>Componentes</h4>
      <p className="muted small">Arrastra al lienzo, o haz clic para agregar a la banda seleccionada.</p>
      <div className="palette">
        {PALETTE.map((item) => (
          <button
            key={item.type}
            type="button"
            className="palette-item"
            draggable
            onDragStart={(e) => {
              e.dataTransfer.setData(PALETTE_MIME, item.type);
              e.dataTransfer.effectAllowed = 'copy';
            }}
            onClick={() => onAdd(item.type)}
          >
            <span className="palette-icon" aria-hidden="true">
              {item.icon}
            </span>
            <span>{ELEMENT_LABELS[item.type]}</span>
          </button>
        ))}
      </div>

      <h4>Bandas</h4>
      <ul className="band-list">
        {bandKeys(definition).map((key) => {
          const active = selection?.band === key;
          const index = typeof key === 'number' ? key : -1;
          return (
            <li key={String(key)} className={active ? 'active' : ''}>
              <button type="button" className="link" onClick={() => onSelect({ band: key, element: null })}>
                {bandLabel(definition, key)}
              </button>
              {index >= 0 && (
                <span className="band-moves">
                  <button
                    type="button"
                    className="icon"
                    aria-label="Subir"
                    disabled={index === 0}
                    onClick={() => {
                      const moved = moveSection(definition, index, -1);
                      onCommit(moved.definition);
                      onSelect({ band: moved.key, element: null });
                    }}
                  >
                    ↑
                  </button>
                  <button
                    type="button"
                    className="icon"
                    aria-label="Bajar"
                    disabled={index === definition.sections.length - 1}
                    onClick={() => {
                      const moved = moveSection(definition, index, 1);
                      onCommit(moved.definition);
                      onSelect({ band: moved.key, element: null });
                    }}
                  >
                    ↓
                  </button>
                </span>
              )}
            </li>
          );
        })}
      </ul>
      <div className="button-col">
        <button
          type="button"
          onClick={() => {
            const added = addSection(definition);
            onCommit(added.definition);
            onSelect({ band: added.key, element: null });
          }}
        >
          + Sección
        </button>
        {!definition.header && (
          <button type="button" onClick={() => { onCommit({ ...definition, header: emptySection('Encabezado') }); onSelect({ band: 'header', element: null }); }}>
            + Encabezado
          </button>
        )}
        {!definition.footer && (
          <button type="button" onClick={() => { onCommit({ ...definition, footer: { ...emptySection('Pie'), height: 10 } }); onSelect({ band: 'footer', element: null }); }}>
            + Pie de página
          </button>
        )}
      </div>
    </div>
  );
}

// ---------------- Datos ----------------

export function DataPanel(props: {
  sampleText: string;
  sampleError: string | null;
  sample: unknown;
  repeatedPath: string | null;
  canInsert: boolean;
  onSampleChange: (text: string) => void;
  onInsert: (expression: string) => void;
  onBindArray: (path: string) => void;
}) {
  const { sampleText, sampleError, sample, repeatedPath, canInsert, onSampleChange, onInsert, onBindArray } = props;
  const tree = fieldTree(sample);

  return (
    <div className="pad data-panel">
      <h4>Campos</h4>
      <p className="muted small">
        {canInsert ? 'Haz clic en un campo para insertarlo en el elemento seleccionado.' : 'Selecciona un texto, QR o código de barras para insertar campos.'}
      </p>
      {tree.length === 0 ? (
        <p className="muted small">Los datos de prueba están vacíos.</p>
      ) : (
        <ul className="field-tree">
          {tree.map((node) => (
            <FieldItem key={node.path} node={node} repeatedPath={repeatedPath} canInsert={canInsert} onInsert={onInsert} onBindArray={onBindArray} />
          ))}
          <li className="sys-fields">
            <span className="muted small">Sistema</span>
            <ul>
              {['sys.pageNumber', 'sys.totalPages', 'sys.date', 'rowNumber'].map((f) => (
                <li key={f}>
                  <button type="button" className="field-chip" disabled={!canInsert} onClick={() => onInsert(`{{${f}}}`)}>
                    {f}
                  </button>
                </li>
              ))}
            </ul>
          </li>
        </ul>
      )}

      <h4>Datos de prueba (JSON)</h4>
      <p className="muted small">Se guardan con la versión y se usan en la vista previa.</p>
      <textarea className={`mono sample-json ${sampleError ? 'invalid' : ''}`} spellCheck={false} value={sampleText} onChange={(e) => onSampleChange(e.target.value)} />
      {sampleError && <p className="field-error">{sampleError}</p>}
    </div>
  );
}

function FieldItem(props: {
  node: FieldNode;
  repeatedPath: string | null;
  canInsert: boolean;
  onInsert: (expression: string) => void;
  onBindArray: (path: string) => void;
}) {
  const { node, repeatedPath, canInsert, onInsert, onBindArray } = props;
  const [open, setOpen] = useState(node.kind === 'array' && node.path === repeatedPath);

  if (node.kind === 'object') {
    return (
      <li>
        <button type="button" className="tree-toggle" onClick={() => setOpen(!open)}>
          {open ? '▾' : '▸'} {node.name}
        </button>
        {open && (
          <ul>
            {node.children.map((c) => (
              <FieldItem key={c.path} node={c} repeatedPath={repeatedPath} canInsert={canInsert} onInsert={onInsert} onBindArray={onBindArray} />
            ))}
          </ul>
        )}
      </li>
    );
  }

  if (node.kind === 'array') {
    const repeated = repeatedPath === node.path;
    return (
      <li>
        <button type="button" className="tree-toggle" onClick={() => setOpen(!open)}>
          {open ? '▾' : '▸'} {node.name} <span className="muted small">[ ]</span>
        </button>
        <button type="button" className="link small" onClick={() => onBindArray(node.path)} title="Repetir la sección seleccionada por cada elemento">
          repetir sección
        </button>
        {open && (
          <ul>
            {(node.itemFields ?? []).map((c) => (
              <li key={c.path}>
                <button
                  type="button"
                  className="field-chip"
                  disabled={!canInsert}
                  title={repeated ? `{{row.${c.path}}}` : `{{data.${node.path}[0].${c.path}}}`}
                  onClick={() => onInsert(repeated ? `{{row.${c.path}}}` : `{{data.${node.path}[0].${c.path}}}`)}
                >
                  {repeated ? 'row.' : ''}
                  {c.name}
                </button>
              </li>
            ))}
          </ul>
        )}
      </li>
    );
  }

  return (
    <li>
      <button type="button" className="field-chip" disabled={!canInsert} title={`{{data.${node.path}}}`} onClick={() => onInsert(`{{data.${node.path}}}`)}>
        {node.name}
        <span className="field-kind">{node.kind === 'number' ? '#' : node.kind === 'boolean' ? '✓' : ''}</span>
      </button>
    </li>
  );
}

/** Ruta del arreglo que repite la banda (para insertar row.*), si la banda es repetida. */
export function repeatedPathOf(definition: TemplateDefinition, band: BandKey | undefined): string | null {
  if (typeof band !== 'number') return null;
  const path = dataSourcePath(definition.sections[band]?.dataSource);
  return path || null;
}

// ---------------- Vista previa ----------------

export function PreviewPanel({ definition, sample, active }: { definition: TemplateDefinition; sample: unknown; active: boolean }) {
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(1);
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const urlRef = useRef<string | null>(null);

  useEffect(() => {
    if (!active) return;

    let cancelled = false;
    const timer = setTimeout(async () => {
      setLoading(true);
      try {
        const result = await api.preview(definition, sample, page);
        if (cancelled) {
          URL.revokeObjectURL(result.url);
          return;
        }
        if (urlRef.current) URL.revokeObjectURL(urlRef.current);
        urlRef.current = result.url;
        setUrl(result.url);
        setTotal(result.totalPages);
        setError(null);
      } catch (e) {
        if (cancelled) return;
        if (e instanceof ApiError && e.message.includes('no existe; el documento tiene')) {
          setPage(1);
        } else {
          setError(e instanceof ApiError ? e.message : 'No se pudo generar la vista previa.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }, 500);

    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [definition, sample, page, active]);

  useEffect(() => () => {
    if (urlRef.current) URL.revokeObjectURL(urlRef.current);
  }, []);

  const openPdf = async () => {
    try {
      const pdf = await api.previewPdf(definition, sample);
      window.open(pdf, '_blank', 'noopener');
      setTimeout(() => URL.revokeObjectURL(pdf), 60_000);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo generar el PDF.');
    }
  };

  /** Plantillas de imagen: el PNG en su tamaño real (96 dpi), como lo entrega la API. */
  const downloadPng = async () => {
    try {
      const result = await api.preview(definition, sample, 1, IMAGE_DPI);
      const a = document.createElement('a');
      a.href = result.url;
      a.download = 'vista-previa.png';
      document.body.appendChild(a);
      a.click();
      a.remove();
      setTimeout(() => URL.revokeObjectURL(result.url), 60_000);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo generar el PNG.');
    }
  };

  const image = isImage(definition);

  return (
    <div className="pad preview-panel">
      <div className="preview-bar">
        <button type="button" className="icon" disabled={page <= 1} onClick={() => setPage(page - 1)} aria-label="Página anterior">
          ‹
        </button>
        <span className="numeric">
          Página {Math.min(page, total)} de {total}
        </span>
        <button type="button" className="icon" disabled={page >= total} onClick={() => setPage(page + 1)} aria-label="Página siguiente">
          ›
        </button>
        <span className="grow" />
        {loading && <span className="muted small">Generando…</span>}
        {image && (
          <button type="button" onClick={downloadPng}>
            Descargar PNG
          </button>
        )}
        <button type="button" onClick={openPdf}>
          Abrir PDF
        </button>
      </div>
      <ErrorBanner message={error} />
      {url && <img className={`preview-image ${error ? 'stale' : ''}`} src={url} alt={`Vista previa, página ${page}`} />}
      <p className="muted small">Se genera con el motor real y los datos de prueba, sin guardar la plantilla.</p>
    </div>
  );
}

// ---------------- Versiones ----------------

export function VersionsPanel(props: {
  templateId: string;
  refreshKey: number;
  canPublish: boolean;
  onLoad: (version: number) => void;
  onRestored: () => void;
  onPublish: (version: number) => void;
}) {
  const { templateId, refreshKey, canPublish, onLoad, onRestored, onPublish } = props;
  const [versions, setVersions] = useState<TemplateVersionSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.templates.versions(templateId).then(setVersions).catch((e) => setError(e instanceof ApiError ? e.message : 'Error'));
  }, [templateId, refreshKey]);

  const restore = async (version: number) => {
    if (!confirm(`¿Crear una versión nueva igual a la v${version}?`)) return;
    try {
      await api.templates.restore(templateId, version);
      onRestored();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Error');
    }
  };

  return (
    <div className="pad">
      <ErrorBanner message={error} />
      {versions === null ? (
        <p className="muted">Cargando…</p>
      ) : (
        <ul className="version-list">
          {versions.map((v) => (
            <li key={v.version}>
              <div className="version-head">
                <strong>v{v.version}</strong>
                {v.isCurrent && <span className="badge draft">Actual</span>}
                {v.isPublished && <span className="badge published">Publicada</span>}
              </div>
              <div className="muted small">{formatDate(v.createdAt)}</div>
              {v.comment && <div className="small">{v.comment}</div>}
              <div className="button-row compact">
                <button type="button" onClick={() => onLoad(v.version)}>
                  Abrir
                </button>
                {!v.isCurrent && (
                  <button type="button" onClick={() => restore(v.version)}>
                    Restaurar
                  </button>
                )}
                {canPublish && !v.isPublished && (
                  <button type="button" onClick={() => onPublish(v.version)}>
                    Publicar
                  </button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
