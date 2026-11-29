import { useCallback, useEffect, useMemo, useState } from 'react';
import { api } from '../api';
import type { Navigate } from '../App';
import type { BuiltInTemplateInfo, DocumentJob, TemplateSummary } from '../types';
import { ErrorBanner, formatDate } from '../ui/Fields';
import { CodeBlock, errorText, GalleryThumb, NewTemplateModal, sizeLabel, StatusBadge, useCatalog } from './shared';

export type DashboardTab = 'home' | 'templates' | 'keys';

interface Props {
  navigate: Navigate;
  onTab: (tab: DashboardTab) => void;
}

// Preferencia de este navegador; si no hay almacenamiento, la bienvenida se muestra siempre.
const WELCOME_KEY = 'documentstudio.welcomeHidden';

function readWelcomeHidden(): boolean {
  try {
    return localStorage.getItem(WELCOME_KEY) === '1';
  } catch {
    return false;
  }
}

function writeWelcomeHidden(hidden: boolean): void {
  try {
    if (hidden) {
      localStorage.setItem(WELCOME_KEY, '1');
    } else {
      localStorage.removeItem(WELCOME_KEY);
    }
  } catch {
    // Sin almacenamiento: solo dura mientras la página esté abierta.
  }
}

export function Home({ navigate, onTab }: Props) {
  const [templates, setTemplates] = useState<TemplateSummary[] | null>(null);
  const [jobs, setJobs] = useState<DocumentJob[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [welcomeHidden, setWelcomeHidden] = useState(readWelcomeHidden);

  const loadJobs = useCallback(() => {
    api.jobs(10).then(setJobs).catch((e) => {
      setJobs([]);
      setError(errorText(e));
    });
  }, []);

  useEffect(() => {
    api.templates
      .list('', false)
      .then((page) => setTemplates(page.items))
      .catch((e) => {
        setTemplates([]);
        setError(errorText(e));
      });
    loadJobs();
  }, [loadJobs]);

  const hideWelcome = (hidden: boolean) => {
    writeWelcomeHidden(hidden);
    setWelcomeHidden(hidden);
  };

  const hasTemplates = (templates?.length ?? 0) > 0;
  const showWelcome = templates !== null && (!hasTemplates || !welcomeHidden);

  return (
    <section className="home">
      <ErrorBanner message={error} onClose={() => setError(null)} />

      {showWelcome && templates && jobs && (
        <Welcome
          templates={templates}
          jobs={jobs}
          canHide={hasTemplates}
          onHide={() => hideWelcome(true)}
          onCreate={() => setCreating(true)}
        />
      )}

      <Gallery navigate={navigate} onError={setError} />

      <div className="home-grid">
        <Activity jobs={jobs} templates={templates ?? []} onRefresh={loadJobs} />
        <RecentTemplates templates={templates} navigate={navigate} onTab={onTab} onCreate={() => setCreating(true)} />
      </div>

      <ApiAccess templates={templates ?? []} onTab={onTab} />

      {welcomeHidden && hasTemplates && (
        <p className="muted small home-foot">
          <button type="button" className="link" onClick={() => hideWelcome(false)}>
            Mostrar la guía de inicio
          </button>
        </p>
      )}

      {creating && <NewTemplateModal onClose={() => setCreating(false)} onCreated={(id) => navigate(`/templates/${id}`)} />}
    </section>
  );
}

// ---------------- Bienvenida ----------------

function Welcome({
  templates,
  jobs,
  canHide,
  onHide,
  onCreate
}: {
  templates: TemplateSummary[];
  jobs: DocumentJob[];
  canHide: boolean;
  onHide: () => void;
  onCreate: () => void;
}) {
  const steps = [
    {
      title: 'Crea una plantilla',
      text: 'En blanco o desde la galería (CFDI e imágenes), que ya trae datos de prueba.',
      done: templates.length > 0
    },
    {
      title: 'Diséñala en el editor',
      text: 'Arrastra campos, ajusta estilos y revisa la vista previa con el motor real.',
      done: templates.some((t) => t.currentVersion > 1)
    },
    {
      title: 'Publícala',
      text: 'La versión publicada es la que usa la API; puedes seguir editando sin afectarla.',
      done: templates.some((t) => t.status === 'Published')
    },
    {
      title: 'Genera documentos',
      text: 'Desde tu sistema, con una API key: PDF directo, por URL o en segundo plano.',
      done: jobs.length > 0
    }
  ];

  return (
    <div className="card welcome">
      <div className="welcome-head">
        <div>
          <h1>Bienvenido a DocumentStudio</h1>
          <p className="muted">Diseña una plantilla y genera PDFs desde tu sistema en cuatro pasos.</p>
        </div>
        {canHide && (
          <button type="button" className="icon" onClick={onHide} aria-label="Ocultar la guía de inicio" title="Ocultar">
            ×
          </button>
        )}
      </div>
      <ol className="steps">
        {steps.map((s, i) => (
          <li key={s.title} className={s.done ? 'done' : undefined}>
            <span className="step-num" aria-hidden="true">
              {s.done ? '✓' : i + 1}
            </span>
            <span>
              <strong>{s.title}</strong>
              <span className="muted small">{s.text}</span>
            </span>
            {s.done && <span className="visually-hidden">(hecho)</span>}
          </li>
        ))}
      </ol>
      {templates.length === 0 && (
        <div>
          <button type="button" className="primary" onClick={onCreate}>
            Crear primera plantilla
          </button>
        </div>
      )}
    </div>
  );
}

// ---------------- Galería ----------------

function Gallery({ navigate, onError }: { navigate: Navigate; onError: (message: string) => void }) {
  const catalog = useCatalog();
  const [busy, setBusy] = useState<string | null>(null);

  if (!catalog || catalog.length === 0) return null;

  const create = async (info: BuiltInTemplateInfo) => {
    setBusy(info.name);
    try {
      const created = await api.templates.fromBuiltIn(info.name, info.label);
      navigate(`/templates/${created.id}`);
    } catch (e) {
      onError(errorText(e));
      setBusy(null);
    }
  };

  const categories = [...new Set(catalog.map((c) => c.category))];

  return (
    <div className="home-block">
      <div className="section-head">
        <h2>Galería</h2>
        <span className="muted small">Un clic crea una copia editable en tu workspace y la abre en el editor.</span>
      </div>
      {categories.map((category) => (
        <div key={category} className="gallery-group">
          <h4>{category === 'Imagen' ? 'Imágenes (PNG)' : category}</h4>
          <div className="gallery">
            {catalog
              .filter((c) => c.category === category)
              .map((b) => (
                <button key={b.name} type="button" className="gallery-card card" onClick={() => create(b)} disabled={busy !== null}>
                  <GalleryThumb name={b.name} label={b.label} />
                  <span className="pick-title">
                    <strong>{b.label}</strong>
                    <span className="size-tag">{sizeLabel(b)}</span>
                  </span>
                  {b.description && <span className="muted small">{b.description}</span>}
                  <span className="gallery-action">{busy === b.name ? 'Creando…' : 'Usar esta plantilla →'}</span>
                </button>
              ))}
          </div>
        </div>
      ))}
    </div>
  );
}

// ---------------- Actividad ----------------

const JOB_STATUS: Record<DocumentJob['status'], { label: string; css: string }> = {
  Queued: { label: 'En cola', css: 'draft' },
  Running: { label: 'Procesando', css: 'draft' },
  Succeeded: { label: 'Listo', css: 'published' },
  Failed: { label: 'Falló', css: 'failed' }
};

function Activity({
  jobs,
  templates,
  onRefresh
}: {
  jobs: DocumentJob[] | null;
  templates: TemplateSummary[];
  onRefresh: () => void;
}) {
  const names = useMemo(() => new Map(templates.map((t) => [t.id, t.name])), [templates]);
  const now = Date.now();

  return (
    <div className="home-block">
      <div className="section-head">
        <h2>Actividad reciente</h2>
        <button type="button" onClick={onRefresh}>
          Actualizar
        </button>
      </div>
      <div className="card">
        {jobs === null ? (
          <p className="muted pad">Cargando…</p>
        ) : jobs.length === 0 ? (
          <div className="empty">
            <p>Todavía no hay trabajos.</p>
            <p className="muted small">
              Aquí aparecen los documentos generados en segundo plano (<code>/api/v1/documents/async</code>). Los que se generan
              directamente no se registran.
            </p>
          </div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Fecha</th>
                  <th>Documento</th>
                  <th>Estado</th>
                  <th aria-label="Archivo" />
                </tr>
              </thead>
              <tbody>
                {jobs.map((j) => {
                  const status = JOB_STATUS[j.status];
                  const expired = j.result ? new Date(j.result.expiresAt).getTime() < now : false;
                  return (
                    <tr key={j.id}>
                      <td className="muted nowrap">{formatDate(j.createdAt)}</td>
                      <td>
                        {j.kind === 'Merge' ? 'Unión de PDFs' : (j.templateId && names.get(j.templateId)) || 'Plantilla'}
                        {j.error && <div className="danger-text small">{j.error}</div>}
                      </td>
                      <td>
                        <span className={`badge ${status.css}`}>{status.label}</span>
                      </td>
                      <td className="actions">
                        {j.result &&
                          (expired ? (
                            <span className="muted small">Vencido</span>
                          ) : (
                            <a href={j.result.url} target="_blank" rel="noreferrer">
                              Abrir
                            </a>
                          ))}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}

// ---------------- Plantillas recientes ----------------

function RecentTemplates({
  templates,
  navigate,
  onTab,
  onCreate
}: {
  templates: TemplateSummary[] | null;
  navigate: Navigate;
  onTab: (tab: DashboardTab) => void;
  onCreate: () => void;
}) {
  const recent = useMemo(
    () => [...(templates ?? [])].sort((a, b) => b.updatedAt.localeCompare(a.updatedAt)).slice(0, 5),
    [templates]
  );

  return (
    <div className="home-block">
      <div className="section-head">
        <h2>Plantillas recientes</h2>
        <button type="button" onClick={() => onTab('templates')}>
          Ver todas
        </button>
      </div>
      <div className="card">
        {templates === null ? (
          <p className="muted pad">Cargando…</p>
        ) : recent.length === 0 ? (
          <div className="empty">
            <p>No hay plantillas.</p>
            <button type="button" className="primary" onClick={onCreate}>
              Nueva plantilla
            </button>
          </div>
        ) : (
          <ul className="recent-list">
            {recent.map((t) => (
              <li key={t.id}>
                <button type="button" className="link strong" onClick={() => navigate(`/templates/${t.id}`)}>
                  {t.name}
                </button>
                <span className="recent-meta">
                  <StatusBadge status={t.status} />
                  <span className="muted small">{formatDate(t.updatedAt)}</span>
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}

// ---------------- Integración por API ----------------

function ApiAccess({ templates, onTab }: { templates: TemplateSummary[]; onTab: (tab: DashboardTab) => void }) {
  const origin = window.location.origin;
  const published = templates.find((t) => t.status === 'Published');
  const templateId = published?.id ?? 'ID_DE_TU_PLANTILLA';

  const renderExample = [
    `curl -X POST "${origin}/api/v1/documents" \\`,
    `  -H "X-API-Key: TU_API_KEY" \\`,
    `  -H "Content-Type: application/json" \\`,
    `  -d '{"templateId":"${templateId}","data":{}}' \\`,
    `  -o documento.pdf`
  ].join('\n');

  const cfdiExample = [
    `curl -X POST "${origin}/api/cfdi/render?attachXml=true" \\`,
    `  -H "X-API-Key: TU_API_KEY" \\`,
    `  -H "Content-Type: application/xml" \\`,
    `  --data-binary @factura.xml \\`,
    `  -o factura.pdf`
  ].join('\n');

  return (
    <div className="home-block">
      <div className="section-head">
        <h2>Integración por API</h2>
      </div>
      <div className="card api-access">
        <div className="api-links">
          <button type="button" className="api-link" onClick={() => onTab('keys')}>
            <strong>API keys</strong>
            <span className="muted small">Crea una key para cada sistema que genere documentos.</span>
          </button>
          <a className="api-link" href="/swagger" target="_blank" rel="noreferrer">
            <strong>Referencia de la API ↗</strong>
            <span className="muted small">Todos los endpoints, con sus parámetros, en Swagger.</span>
          </a>
        </div>
        <CodeBlock
          label={published ? `Generar un PDF con "${published.name}"` : 'Generar un PDF con una plantilla publicada'}
          value={renderExample}
        />
        <CodeBlock label="PDF de un CFDI: la plantilla se elige por el tipo de comprobante" value={cfdiExample} />
        <p className="muted small">
          En PowerShell usa <code>curl.exe</code> y cambia la <code>\</code> del final de cada línea por <code>`</code>. En{' '}
          <code>data</code> van los campos que usa la plantilla; puedes copiarlos de sus datos de prueba en el editor.
        </p>
      </div>
    </div>
  );
}
