import { useCallback, useEffect, useMemo, useState } from 'react';
import { api, ApiError } from '../api';
import type { Navigate } from '../App';
import { StatusBadge } from '../dashboard/Dashboard';
import { getBand, newElement, normalize, type BandKey, type Selection } from '../model';
import type { ElementType, SessionInfo, TemplateDefinition, TemplateDetail } from '../types';
import { ErrorBanner, Modal, TextField } from '../ui/Fields';
import { Canvas } from './Canvas';
import { addElement, duplicateElement, removeElement, updateBand, updateElement } from './ops';
import { DataPanel, DesignPanel, PreviewPanel, repeatedPathOf, VersionsPanel } from './Panels';
import { Properties } from './Properties';
import { useHistory } from './useHistory';

interface Props {
  templateId: string;
  session: SessionInfo;
  navigate: Navigate;
  /** Sesión limitada a la plantilla: sin volver al dashboard ni publicar. */
  embedded: boolean;
}

const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2];

export function EditorPage({ templateId, navigate, embedded }: Props) {
  const [detail, setDetail] = useState<TemplateDetail | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const history = useHistory<TemplateDefinition | null>(null);
  const definition = history.value;

  const [name, setName] = useState('');
  const [sampleText, setSampleText] = useState('{}');
  const [saved, setSaved] = useState<string>('');
  const [selection, setSelection] = useState<Selection | null>(null);
  const [zoom, setZoom] = useState(1);
  const [snap, setSnap] = useState(true);
  const [leftTab, setLeftTab] = useState<'design' | 'data'>('design');
  const [rightTab, setRightTab] = useState<'props' | 'preview' | 'versions'>('props');
  const [notice, setNotice] = useState<{ kind: 'info' | 'error'; text: string } | null>(null);
  const [saving, setSaving] = useState(false);
  const [saveOpen, setSaveOpen] = useState(false);
  const [comment, setComment] = useState('');
  const [viewing, setViewing] = useState<number | null>(null);
  const [versionsKey, setVersionsKey] = useState(0);

  // ---- Datos de prueba ----
  const { sample, sampleError } = useMemo(() => {
    try {
      return { sample: JSON.parse(sampleText || '{}') as unknown, sampleError: null };
    } catch (e) {
      return { sample: null, sampleError: `JSON inválido: ${(e as Error).message}` };
    }
  }, [sampleText]);

  // El último JSON válido, para que la vista previa no falle mientras se escribe.
  const [lastSample, setLastSample] = useState<unknown>({});
  useEffect(() => {
    if (!sampleError) setLastSample(sample);
  }, [sample, sampleError]);

  // ---- Carga ----
  const apply = useCallback(
    (template: TemplateDetail, version: number | null = null) => {
      const { definition: normalized, migrated } = normalize(template.definition);
      const text = JSON.stringify(template.sampleData ?? {}, null, 2);
      history.reset(normalized);
      setSampleText(text);
      setName(template.name);
      setSaved(snapshot(normalized, text, template.name));
      setSelection(null);
      setViewing(version);
      if (migrated) {
        setNotice({ kind: 'info', text: 'Los elementos sin sección se pasaron a una sección "Contenido". Se guardará así.' });
      }
    },
    [history]
  );

  useEffect(() => {
    api.templates
      .get(templateId)
      .then((t) => {
        setDetail(t);
        apply(t);
      })
      .catch((e) => setLoadError(e instanceof ApiError ? e.message : 'No se pudo cargar la plantilla.'));
  }, [templateId]);

  const dirty = definition !== null && snapshot(definition, sampleText, name) !== saved;

  useEffect(() => {
    const warn = (e: BeforeUnloadEvent) => {
      if (dirty) e.preventDefault();
    };
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  // ---- Edición ----
  const commit = useCallback((next: TemplateDefinition) => history.commit(next), [history]);

  const addAt = useCallback(
    (type: ElementType, band: BandKey, x: number, y: number) => {
      if (!definition) return;
      const added = addElement(definition, band, newElement(type, x, y));
      history.commit(added.definition);
      setSelection({ band, element: added.index });
      setRightTab('props');
    },
    [definition, history]
  );

  const addToSelected = (type: ElementType) => {
    if (!definition) return;
    const band = selection && getBand(definition, selection.band) ? selection.band : definition.sections.length ? 0 : 'header';
    addAt(type, band, 5, 2);
  };

  const selectedElement = definition && selection?.element != null ? getBand(definition, selection.band)?.elements[selection.element] : undefined;
  const canInsert = !!selectedElement && ['text', 'qr', 'barcode', 'image'].includes(selectedElement.type);

  const insertExpression = (expression: string) => {
    if (!definition || !selection || selection.element === null || !selectedElement) return;
    const patch =
      selectedElement.type === 'text'
        ? { value: selectedElement.value ? `${selectedElement.value} ${expression}` : expression }
        : selectedElement.type === 'image'
          ? { source: expression }
          : { value: expression };
    commit(updateElement(definition, selection.band, selection.element, patch));
  };

  const bindArray = (path: string) => {
    if (!definition) return;
    if (!selection || typeof selection.band !== 'number') {
      setNotice({ kind: 'info', text: 'Selecciona una sección del cuerpo para repetirla por cada elemento del arreglo.' });
      return;
    }
    commit(updateBand(definition, selection.band, (s) => ({ ...s, dataSource: `data.${path}` })));
  };

  // ---- Guardar y publicar ----
  const save = async () => {
    if (!definition || !detail) return;
    if (sampleError) {
      setNotice({ kind: 'error', text: 'Corrige el JSON de los datos de prueba antes de guardar.' });
      setLeftTab('data');
      return;
    }

    setSaving(true);
    try {
      const updated = await api.templates.update(templateId, {
        name: name.trim() !== detail.name ? name.trim() : undefined,
        definition,
        sampleData: sample,
        comment: comment.trim() || undefined
      });
      setDetail(updated);
      setSaved(snapshot(definition, sampleText, name.trim()));
      setViewing(null);
      setSaveOpen(false);
      setComment('');
      setVersionsKey((k) => k + 1);
      setNotice({ kind: 'info', text: `Guardado como versión ${updated.currentVersion}.` });

      // Aviso para la app que incrusta el editor.
      if (window.parent !== window) {
        window.parent.postMessage({ type: 'documentstudio:saved', templateId, version: updated.currentVersion }, '*');
      }
    } catch (e) {
      setNotice({ kind: 'error', text: e instanceof ApiError ? e.message : 'No se pudo guardar.' });
    } finally {
      setSaving(false);
    }
  };

  const publish = async (version: number) => {
    try {
      await api.templates.publish(templateId, version);
      setDetail(await api.templates.get(templateId));
      setVersionsKey((k) => k + 1);
      setNotice({ kind: 'info', text: `Versión ${version} publicada: es la que se usa al generar.` });
    } catch (e) {
      setNotice({ kind: 'error', text: e instanceof ApiError ? e.message : 'No se pudo publicar.' });
    }
  };

  const loadVersion = async (version: number) => {
    if (dirty && !confirm('Hay cambios sin guardar. ¿Descartarlos y abrir la otra versión?')) return;
    try {
      const v = await api.templates.version(templateId, version);
      apply({ ...detail!, definition: v.definition, sampleData: v.sampleData }, v.isCurrent ? null : version);
    } catch (e) {
      setNotice({ kind: 'error', text: e instanceof ApiError ? e.message : 'No se pudo abrir la versión.' });
    }
  };

  const reloadCurrent = async () => {
    const t = await api.templates.get(templateId);
    setDetail(t);
    apply(t);
    setVersionsKey((k) => k + 1);
    setNotice({ kind: 'info', text: `Restaurada como versión ${t.currentVersion}.` });
  };

  // ---- Teclado ----
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement;
      const typing = ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName);
      const mod = e.ctrlKey || e.metaKey;

      if (mod && e.key.toLowerCase() === 's') {
        e.preventDefault();
        setSaveOpen(true);
        return;
      }
      if (typing || !definition) return;

      if (mod && e.key.toLowerCase() === 'z') {
        e.preventDefault();
        if (e.shiftKey) history.redo();
        else history.undo();
        return;
      }
      if (mod && e.key.toLowerCase() === 'y') {
        e.preventDefault();
        history.redo();
        return;
      }
      if (!selection || selection.element === null) return;
      const { band, element } = selection;

      if (e.key === 'Delete' || e.key === 'Backspace') {
        e.preventDefault();
        commit(removeElement(definition, band, element));
        setSelection({ band, element: null });
      } else if (mod && e.key.toLowerCase() === 'd') {
        e.preventDefault();
        const copy = duplicateElement(definition, band, element);
        if (copy) {
          commit(copy.definition);
          setSelection({ band, element: copy.index });
        }
      } else if (e.key.startsWith('Arrow')) {
        e.preventDefault();
        const current = getBand(definition, band)?.elements[element];
        if (!current) return;
        const step = e.shiftKey ? 5 : snap ? 1 : 0.1;
        const dx = e.key === 'ArrowLeft' ? -step : e.key === 'ArrowRight' ? step : 0;
        const dy = e.key === 'ArrowUp' ? -step : e.key === 'ArrowDown' ? step : 0;
        commit(updateElement(definition, band, element, { x: Math.max(0, current.x + dx), y: Math.max(0, current.y + dy) }));
      } else if (e.key === 'Escape') {
        setSelection(null);
      }
    };

    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [definition, selection, history, commit, snap]);

  // ---- Render ----
  if (loadError) {
    return (
      <div className="center-screen">
        <div className="card pad">
          <ErrorBanner message={loadError} />
          {!embedded && (
            <button type="button" onClick={() => navigate('/')}>
              Volver a las plantillas
            </button>
          )}
        </div>
      </div>
    );
  }

  if (!detail || !definition) {
    return <div className="center-screen muted">Cargando plantilla…</div>;
  }

  return (
    <div className="editor">
      <header className="topbar editor-bar">
        {!embedded && (
          <button
            type="button"
            className="link back"
            onClick={() => (!dirty || confirm('Hay cambios sin guardar. ¿Salir de todas formas?')) && navigate('/')}
          >
            ‹ Plantillas
          </button>
        )}
        <input className="title-input" value={name} onChange={(e) => setName(e.target.value)} aria-label="Nombre de la plantilla" maxLength={200} />
        <StatusBadge status={detail.status} />
        <span className="muted small numeric">
          v{detail.currentVersion}
          {detail.publishedVersion ? ` · publicada v${detail.publishedVersion}` : ''}
        </span>

        <span className="divider" />
        <button type="button" className="icon" onClick={history.undo} disabled={!history.canUndo} title="Deshacer (Ctrl+Z)" aria-label="Deshacer">
          ↶
        </button>
        <button type="button" className="icon" onClick={history.redo} disabled={!history.canRedo} title="Rehacer (Ctrl+Y)" aria-label="Rehacer">
          ↷
        </button>
        <span className="divider" />
        <button type="button" className="icon" onClick={() => setZoom(ZOOMS[Math.max(0, ZOOMS.indexOf(zoom) - 1)])} aria-label="Alejar">
          −
        </button>
        <span className="numeric zoom-label">{Math.round(zoom * 100)}%</span>
        <button type="button" className="icon" onClick={() => setZoom(ZOOMS[Math.min(ZOOMS.length - 1, ZOOMS.indexOf(zoom) + 1)])} aria-label="Acercar">
          +
        </button>
        <label className="check compact" title="Mover y redimensionar en pasos de 1 mm">
          <input type="checkbox" checked={snap} onChange={(e) => setSnap(e.target.checked)} />
          <span>Ajustar a 1 mm</span>
        </label>

        <span className="grow" />
        {dirty && <span className="dirty-dot">Cambios sin guardar</span>}
        <button type="button" className="primary" onClick={() => setSaveOpen(true)} disabled={saving || (!dirty && viewing === null)}>
          Guardar
        </button>
        {!embedded && (
          <button type="button" onClick={() => publish(detail.currentVersion)} disabled={dirty || detail.publishedVersion === detail.currentVersion} title={dirty ? 'Guarda antes de publicar' : undefined}>
            Publicar v{detail.currentVersion}
          </button>
        )}
      </header>

      {viewing !== null && (
        <div className="banner warning slim">
          Estás viendo la versión {viewing}. Si guardas, se crea una versión nueva con este contenido.
        </div>
      )}
      {notice && (
        <div className={`banner ${notice.kind === 'error' ? 'error' : 'info'} slim`} role="status">
          <span>{notice.text}</span>
          <button type="button" className="icon" onClick={() => setNotice(null)} aria-label="Cerrar">
            ×
          </button>
        </div>
      )}

      <div className="editor-body">
        <aside className="side left">
          <div className="side-tabs">
            <button type="button" className={leftTab === 'design' ? 'active' : ''} onClick={() => setLeftTab('design')}>
              Diseño
            </button>
            <button type="button" className={leftTab === 'data' ? 'active' : ''} onClick={() => setLeftTab('data')}>
              Datos{sampleError ? ' ⚠' : ''}
            </button>
          </div>
          <div className="side-scroll">
            {leftTab === 'design' ? (
              <DesignPanel definition={definition} selection={selection} onAdd={addToSelected} onCommit={commit} onSelect={setSelection} />
            ) : (
              <DataPanel
                sampleText={sampleText}
                sampleError={sampleError}
                sample={lastSample}
                repeatedPath={repeatedPathOf(definition, selection?.band)}
                canInsert={canInsert}
                onSampleChange={setSampleText}
                onInsert={insertExpression}
                onBindArray={bindArray}
              />
            )}
          </div>
        </aside>

        <main className="canvas-area">
          <Canvas
            definition={definition}
            selection={selection}
            zoom={zoom}
            snap={snap}
            onSelect={setSelection}
            onBegin={history.begin}
            onUpdate={(change) => history.update((d) => (d ? change(d) : d))}
            onEnd={history.end}
            onDropElement={addAt}
          />
        </main>

        <aside className="side right">
          <div className="side-tabs">
            <button type="button" className={rightTab === 'props' ? 'active' : ''} onClick={() => setRightTab('props')}>
              Propiedades
            </button>
            <button type="button" className={rightTab === 'preview' ? 'active' : ''} onClick={() => setRightTab('preview')}>
              Vista previa
            </button>
            <button type="button" className={rightTab === 'versions' ? 'active' : ''} onClick={() => setRightTab('versions')}>
              Versiones
            </button>
          </div>
          <div className="side-scroll">
            {rightTab === 'props' && <Properties definition={definition} selection={selection} onCommit={commit} onSelect={setSelection} />}
            {rightTab === 'preview' && <PreviewPanel definition={definition} sample={lastSample} active />}
            {rightTab === 'versions' && (
              <VersionsPanel
                templateId={templateId}
                refreshKey={versionsKey}
                canPublish={!embedded}
                onLoad={loadVersion}
                onRestored={reloadCurrent}
                onPublish={publish}
              />
            )}
          </div>
        </aside>
      </div>

      {saveOpen && (
        <Modal
          title="Guardar versión"
          onClose={() => setSaveOpen(false)}
          footer={
            <>
              <button type="button" onClick={() => setSaveOpen(false)}>
                Cancelar
              </button>
              <button type="button" className="primary" onClick={save} disabled={saving}>
                {saving ? 'Guardando…' : `Guardar como v${detail.currentVersion + 1}`}
              </button>
            </>
          }
        >
          <p className="muted">Cada guardado crea una versión nueva; las anteriores se conservan y se pueden restaurar.</p>
          <TextField label="Comentario (opcional)" value={comment} onChange={setComment} placeholder="Qué cambió" />
        </Modal>
      )}
    </div>
  );
}

function snapshot(definition: TemplateDefinition, sampleText: string, name: string): string {
  return JSON.stringify([definition, sampleText, name.trim()]);
}
