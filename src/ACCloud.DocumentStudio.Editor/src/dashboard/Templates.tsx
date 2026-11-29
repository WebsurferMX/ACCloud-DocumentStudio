import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { api } from '../api';
import type { Navigate } from '../App';
import type { EditorSession, TemplateDefinition, TemplateSummary } from '../types';
import { ErrorBanner, Field, formatDate, Modal } from '../ui/Fields';
import type { DashboardTab } from './Home';
import { CanvaImportModal, CanvaLinkModal, CopyBox, errorText, NewTemplateModal, StatusBadge, type GalleryCategory } from './shared';

/** Formato del archivo de exportación (uno o varios en un arreglo). */
const EXPORT_FORMAT = 'documentstudio-template';

interface ExportedTemplate {
  format: typeof EXPORT_FORMAT;
  version: 1;
  name: string;
  description?: string | null;
  definition: TemplateDefinition;
  sampleData?: unknown;
}

type Creating = { start: string; category?: GalleryCategory; hint?: string } | null;

export function Templates({ navigate, onTab }: { navigate: Navigate; onTab: (tab: DashboardTab) => void }) {
  const [items, setItems] = useState<TemplateSummary[] | null>(null);
  const [search, setSearch] = useState('');
  const [showArchived, setShowArchived] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [creating, setCreating] = useState<Creating>(null);
  const [importingCanva, setImportingCanva] = useState(false);
  const [importingCanvaLink, setImportingCanvaLink] = useState(false);
  const [embedFor, setEmbedFor] = useState<TemplateSummary | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState<string | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const load = useCallback(() => {
    // La API busca por nombre y descripción; el ID se filtra aquí.
    const term = search.trim();
    const byId = /^[0-9a-f-]{4,36}$/i.test(term);
    api.templates
      .list(byId ? '' : term, showArchived)
      .then((page) => {
        const list = byId
          ? page.items.filter((t) => t.id.toLowerCase().includes(term.toLowerCase()) || t.name.toLowerCase().includes(term.toLowerCase()))
          : page.items;
        setItems(list);
        setSelected((prev) => new Set([...prev].filter((id) => list.some((t) => t.id === id))));
      })
      .catch((e) => setError(errorText(e)));
  }, [search, showArchived]);

  useEffect(() => {
    const timer = setTimeout(load, 250);
    return () => clearTimeout(timer);
  }, [load]);

  const selectable = useMemo(() => (items ?? []).filter((t) => t.status !== 'Archived'), [items]);
  const allSelected = selectable.length > 0 && selectable.every((t) => selected.has(t.id));
  const chosen = selectable.filter((t) => selected.has(t.id));

  const toggle = (id: string) =>
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const toggleAll = () => setSelected(allSelected ? new Set() : new Set(selectable.map((t) => t.id)));

  const run = async (label: string, action: () => Promise<void>) => {
    setBusy(label);
    setError(null);
    setNotice(null);
    try {
      await action();
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : errorText(e));
    } finally {
      setBusy(null);
    }
  };

  const archive = (templates: TemplateSummary[]) => {
    const text =
      templates.length === 1
        ? `¿Archivar "${templates[0].name}"? Deja de poder usarse para generar, pero se conserva su historial.`
        : `¿Archivar ${templates.length} plantillas? Dejan de poder usarse para generar, pero se conserva su historial.`;
    if (!confirm(text)) return;
    void run('archive', async () => {
      for (const t of templates) await api.templates.archive(t.id);
      setSelected(new Set());
      load();
    });
  };

  const duplicate = (template: TemplateSummary) =>
    run(`dup-${template.id}`, async () => {
      const detail = await api.templates.get(template.id);
      const copy = await api.templates.create(`Copia de ${detail.name}`, detail.definition, detail.sampleData ?? null, detail.description);
      setNotice(`Se creó "${copy.name}" como borrador.`);
      load();
    });

  const exportTemplates = (templates: TemplateSummary[]) =>
    run('export', async () => {
      const exported: ExportedTemplate[] = [];
      for (const t of templates) {
        const d = await api.templates.get(t.id);
        exported.push({ format: EXPORT_FORMAT, version: 1, name: d.name, description: d.description, definition: d.definition, sampleData: d.sampleData });
      }
      const single = exported.length === 1;
      download(
        single ? `${fileSafe(exported[0].name)}.json` : `plantillas-documentstudio-${exported.length}.json`,
        JSON.stringify(single ? exported[0] : exported, null, 2)
      );
    });

  const importFile = (file: File) =>
    run('import', async () => {
      let parsed: unknown;
      try {
        parsed = JSON.parse(await file.text());
      } catch {
        throw new Error('El archivo no es un JSON válido.');
      }
      const list = (Array.isArray(parsed) ? parsed : [parsed]) as Partial<ExportedTemplate>[];
      if (list.length === 0 || list.some((t) => !t || typeof t !== 'object' || !t.definition || !t.name)) {
        throw new Error('El archivo no tiene el formato de una plantilla exportada de DocumentStudio.');
      }
      for (const t of list) {
        await api.templates.create(t.name!, t.definition!, t.sampleData ?? null, t.description);
      }
      setNotice(list.length === 1 ? `Se importó "${list[0].name}" como borrador.` : `Se importaron ${list.length} plantillas como borradores.`);
      load();
    });

  return (
    <section className="templates-page">
      <div className="section-head">
        <h1>Plantillas</h1>
        <button type="button" className="primary" onClick={() => setCreating({ start: 'blank' })}>
          Nueva plantilla
        </button>
      </div>

      <Resources onTab={onTab} />

      <div className="card quick-start">
        <h4>Inicio rápido</h4>
        <div className="quick-grid">
          <QuickCard
            icon="📄"
            tone="blue"
            title="Plantilla en blanco"
            text="Tamaño carta, con encabezado y cuerpo. Diseña desde cero en el editor."
            onClick={() => setCreating({ start: 'blank', category: 'Documentos' })}
          />
          <QuickCard
            icon="🧾"
            tone="green"
            title="Desde la galería CFDI"
            text="Factura, nota de crédito, pago, nómina o traslado, con datos de prueba."
            onClick={() => setCreating({ start: 'first', category: 'CFDI' })}
          />
          <QuickCard
            icon="🖼️"
            tone="pink"
            title="Plantilla de imagen"
            text="PNG con tamaño en píxeles: posts, historias, banners, certificados y cupones."
            onClick={() => setCreating({ start: 'first', category: 'Imagen' })}
          />
          <QuickCard
            icon="🔗"
            tone="teal"
            title="Enlace de Canva"
            text="Pega el enlace de vista pública de tu diseño y conviértelo en plantilla editable."
            onClick={() => setImportingCanvaLink(true)}
          />
          <QuickCard
            icon="🎨"
            tone="teal"
            title="Importar desde Canva (.pptx)"
            text="Sube tu diseño descargado como PowerPoint. La vía más estable."
            onClick={() => setImportingCanva(true)}
          />
          <QuickCard
            icon="🗂️"
            tone="amber"
            title="Formato oficial con fondo"
            text="Usa un PDF o una imagen como fondo de página y coloca los campos encima."
            onClick={() =>
              setCreating({
                start: 'blank',
                hint: 'Al abrir el editor, sin ningún elemento seleccionado, busca la sección Fondo en las propiedades de la página y sube tu PDF o imagen.'
              })
            }
          />
          <QuickCard
            icon="⬆️"
            tone="violet"
            title="Importar plantilla"
            text="Un archivo .json exportado desde DocumentStudio, de este u otro workspace."
            onClick={() => fileInput.current?.click()}
          />
        </div>
      </div>

      <ErrorBanner message={error} onClose={() => setError(null)} />
      {notice && (
        <p className="banner info">
          <span>{notice}</span>
          <button type="button" className="icon" onClick={() => setNotice(null)} aria-label="Cerrar aviso">
            ×
          </button>
        </p>
      )}

      <div className="toolbar-row templates-toolbar">
        <input type="search" placeholder="Buscar por nombre, descripción o ID" value={search} onChange={(e) => setSearch(e.target.value)} />
        <label className="check">
          <input type="checkbox" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />
          <span>Mostrar archivadas</span>
        </label>
        <div className="toolbar-actions">
          <button type="button" className="danger-outline" disabled={chosen.length === 0 || busy !== null} onClick={() => archive(chosen)}>
            Archivar{chosen.length ? ` (${chosen.length})` : ''}
          </button>
          <button type="button" disabled={chosen.length === 0 || busy !== null} onClick={() => exportTemplates(chosen)}>
            {busy === 'export' ? 'Exportando…' : `Exportar${chosen.length ? ` (${chosen.length})` : ''}`}
          </button>
          <button type="button" disabled={busy !== null} onClick={() => fileInput.current?.click()}>
            {busy === 'import' ? 'Importando…' : 'Importar'}
          </button>
          <button type="button" disabled={busy !== null} onClick={load}>
            Actualizar
          </button>
        </div>
        <input
          ref={fileInput}
          type="file"
          accept="application/json,.json"
          hidden
          onChange={(e) => {
            const file = e.target.files?.[0];
            e.target.value = '';
            if (file) importFile(file);
          }}
        />
      </div>

      {items === null ? (
        <p className="muted">Cargando…</p>
      ) : items.length === 0 ? (
        <div className="empty card">
          <p>No hay plantillas{search ? ' que coincidan' : ''}.</p>
          {!search && (
            <button type="button" className="primary" onClick={() => setCreating({ start: 'blank' })}>
              Crear la primera
            </button>
          )}
        </div>
      ) : (
        <div className="table-wrap card">
          <table className="templates-table">
            <thead>
              <tr>
                <th className="col-check">
                  <input type="checkbox" checked={allSelected} onChange={toggleAll} disabled={selectable.length === 0} aria-label="Seleccionar todas" />
                </th>
                <th>ID</th>
                <th>Nombre</th>
                <th>Estado</th>
                <th>Versión</th>
                <th>Modificada</th>
                <th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {items.map((t) => {
                const archived = t.status === 'Archived';
                return (
                  <tr key={t.id} className={selected.has(t.id) ? 'selected' : undefined}>
                    <td className="col-check">
                      <input
                        type="checkbox"
                        checked={selected.has(t.id)}
                        onChange={() => toggle(t.id)}
                        disabled={archived}
                        aria-label={`Seleccionar ${t.name}`}
                      />
                    </td>
                    <td>
                      <IdCell id={t.id} />
                    </td>
                    <td>
                      <button type="button" className="link strong" onClick={() => navigate(`/templates/${t.id}`)} disabled={archived}>
                        {t.name}
                      </button>
                      {t.description && <div className="muted small">{t.description}</div>}
                    </td>
                    <td>
                      <StatusBadge status={t.status} />
                    </td>
                    <td className="numeric nowrap">
                      v{t.currentVersion}
                      {t.publishedVersion ? <span className="muted small"> · pub. v{t.publishedVersion}</span> : null}
                    </td>
                    <td className="nowrap">
                      <div>{relativeTime(t.updatedAt)}</div>
                      <div className="muted small">{formatDate(t.updatedAt)}</div>
                    </td>
                    <td className="actions">
                      {!archived && (
                        <>
                          <button type="button" className="compact" onClick={() => duplicate(t)} disabled={busy !== null} title="Crear una copia como borrador">
                            {busy === `dup-${t.id}` ? 'Duplicando…' : 'Duplicar'}
                          </button>
                          <button type="button" className="compact" onClick={() => setEmbedFor(t)}>
                            Incrustar
                          </button>
                          <button type="button" className="compact danger-text" onClick={() => archive([t])} disabled={busy !== null}>
                            Archivar
                          </button>
                          <button type="button" className="compact primary" onClick={() => navigate(`/templates/${t.id}`)}>
                            Editar
                          </button>
                        </>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {creating && (
        <NewTemplateModal
          initialStart={creating.start}
          initialCategory={creating.category}
          hint={creating.hint}
          onClose={() => setCreating(null)}
          onCreated={(id) => navigate(`/templates/${id}`)}
        />
      )}
      {importingCanva && <CanvaImportModal onClose={() => setImportingCanva(false)} onOpen={(id) => navigate(`/templates/${id}`)} />}
      {importingCanvaLink && <CanvaLinkModal onClose={() => setImportingCanvaLink(false)} onOpen={(id) => navigate(`/templates/${id}`)} />}
      {embedFor && <EmbedModal template={embedFor} onClose={() => setEmbedFor(null)} />}
    </section>
  );
}

// ---------------- Piezas ----------------

function Resources({ onTab }: { onTab: (tab: DashboardTab) => void }) {
  return (
    <div className="card resources">
      <div>
        <h3>Primeros pasos</h3>
        <ul>
          <li>
            <button type="button" className="link" onClick={() => onTab('home')}>
              Guía de inicio: de la plantilla al primer PDF
            </button>
          </li>
          <li>
            <button type="button" className="link" onClick={() => onTab('home')}>
              Galería: CFDI e imágenes listas, con datos de prueba
            </button>
          </li>
          <li>
            <button type="button" className="link" onClick={() => onTab('keys')}>
              Crear una API key para tu sistema
            </button>
          </li>
        </ul>
      </div>
      <div>
        <h3>Integración</h3>
        <ul>
          <li>
            <a href="/swagger" target="_blank" rel="noreferrer">
              Referencia de la API (Swagger) ↗
            </a>
          </li>
          <li>
            <button type="button" className="link" onClick={() => onTab('home')}>
              Ejemplos con curl: PDF desde plantilla y desde XML CFDI
            </button>
          </li>
          <li>
            <span className="muted">Incrustar el editor en tu aplicación: botón “Incrustar” de cada plantilla</span>
          </li>
        </ul>
      </div>
    </div>
  );
}

function QuickCard(props: { icon: string; tone: string; title: string; text: string; onClick: () => void }) {
  return (
    <button type="button" className="quick-card" onClick={props.onClick}>
      <span className={`quick-icon ${props.tone}`} aria-hidden="true">
        {props.icon}
      </span>
      <span>
        <strong>{props.title}</strong>
        <span className="muted small">{props.text}</span>
      </span>
    </button>
  );
}

function IdCell({ id }: { id: string }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(id);
      setCopied(true);
      setTimeout(() => setCopied(false), 1200);
    } catch {
      // Sin portapapeles: el ID completo está en el title.
    }
  };
  return (
    <button type="button" className="id-cell mono" onClick={copy} title={`${id} — clic para copiar`}>
      {copied ? 'Copiado' : id.slice(0, 8)}
    </button>
  );
}

function EmbedModal({ template, onClose }: { template: TemplateSummary; onClose: () => void }) {
  const [session, setSession] = useState<EditorSession | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.createTemplateSession(template.id, 60).then(setSession).catch((e) => setError(errorText(e)));
  }, [template.id]);

  const snippet = session
    ? `<iframe src="${session.editorUrl}" style="width:100%;height:800px;border:0"></iframe>`
    : '';

  return (
    <Modal title={`Incrustar "${template.name}"`} onClose={onClose} footer={<button type="button" onClick={onClose}>Cerrar</button>}>
      <p className="muted">
        Este enlace abre el editor solo para esta plantilla: puede guardar versiones y ver la vista previa, pero no publicar,
        archivar ni ver otras plantillas. Vence en 1 hora.
      </p>
      <p className="muted small">
        En producción, tu servidor crea el enlace con <code>POST /api/v1/editor-sessions</code> y su API key, justo antes de mostrarlo.
        Para incrustarlo en otro dominio, agrégalo a <code>Editor:AllowedFrameAncestors</code>.
      </p>
      <ErrorBanner message={error} />
      {session && (
        <>
          <Field label="Enlace">
            <CopyBox value={session.editorUrl} />
          </Field>
          <Field label="Código del iframe">
            <CopyBox value={snippet} />
          </Field>
          <p className="muted small">Vence: {formatDate(session.expiresAt)}</p>
        </>
      )}
    </Modal>
  );
}

// ---------------- Utilidades ----------------

function relativeTime(value: string): ReactNode {
  const diff = Date.now() - new Date(value).getTime();
  const minutes = Math.round(diff / 60000);
  if (minutes < 1) return 'hace un momento';
  if (minutes < 60) return `hace ${minutes} min`;
  const hours = Math.round(minutes / 60);
  if (hours < 24) return `hace ${hours} h`;
  const days = Math.round(hours / 24);
  if (days === 1) return 'ayer';
  if (days < 30) return `hace ${days} días`;
  const months = Math.round(days / 30);
  return months < 12 ? `hace ${months} ${months === 1 ? 'mes' : 'meses'}` : `hace ${Math.round(months / 12)} años`;
}

function fileSafe(name: string): string {
  return name.replace(/[^\p{L}\p{N}._-]+/gu, '-').replace(/^-+|-+$/g, '').slice(0, 80) || 'plantilla';
}

function download(fileName: string, content: string): void {
  const url = URL.createObjectURL(new Blob([content], { type: 'application/json' }));
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
