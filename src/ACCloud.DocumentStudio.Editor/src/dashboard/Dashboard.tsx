import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api';
import type { Navigate } from '../App';
import { emptyDefinition } from '../model';
import type { ApiKeyInfo, CreatedApiKey, EditorSession, SessionInfo, TemplateSummary } from '../types';
import { ErrorBanner, Field, formatDate, Modal } from '../ui/Fields';

interface Props {
  session: SessionInfo;
  navigate: Navigate;
  onLogout: () => void;
}

export function Dashboard({ session, navigate, onLogout }: Props) {
  const [tab, setTab] = useState<'templates' | 'keys'>('templates');

  return (
    <div className="dashboard">
      <header className="topbar">
        <div className="brand">
          <span className="brand-mark" aria-hidden="true" />
          <span>DocumentStudio</span>
        </div>
        <nav className="tabs" aria-label="Secciones">
          <button type="button" className={tab === 'templates' ? 'active' : ''} onClick={() => setTab('templates')}>
            Plantillas
          </button>
          <button type="button" className={tab === 'keys' ? 'active' : ''} onClick={() => setTab('keys')}>
            API keys
          </button>
        </nav>
        <div className="topbar-end">
          <span className="muted" title={session.workspaceId}>
            {session.workspaceName}
          </span>
          <button type="button" onClick={onLogout}>
            Salir
          </button>
        </div>
      </header>
      <main className="dashboard-main">{tab === 'templates' ? <Templates navigate={navigate} /> : <ApiKeys />}</main>
    </div>
  );
}

function errorText(e: unknown): string {
  return e instanceof ApiError ? e.message : 'Ocurrió un error inesperado.';
}

// ---------------- Plantillas ----------------

function Templates({ navigate }: { navigate: Navigate }) {
  const [items, setItems] = useState<TemplateSummary[] | null>(null);
  const [search, setSearch] = useState('');
  const [showArchived, setShowArchived] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [embedFor, setEmbedFor] = useState<TemplateSummary | null>(null);

  const load = useCallback(() => {
    api.templates
      .list(search, showArchived)
      .then((page) => setItems(page.items))
      .catch((e) => setError(errorText(e)));
  }, [search, showArchived]);

  useEffect(() => {
    const timer = setTimeout(load, 250);
    return () => clearTimeout(timer);
  }, [load]);

  const archive = async (template: TemplateSummary) => {
    if (!confirm(`¿Archivar "${template.name}"? Deja de poder usarse para generar, pero se conserva su historial.`)) return;
    try {
      await api.templates.archive(template.id);
      load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <section>
      <div className="section-head">
        <h1>Plantillas</h1>
        <button type="button" className="primary" onClick={() => setCreating(true)}>
          Nueva plantilla
        </button>
      </div>
      <ErrorBanner message={error} onClose={() => setError(null)} />
      <div className="toolbar-row">
        <input type="search" placeholder="Buscar por nombre o descripción" value={search} onChange={(e) => setSearch(e.target.value)} />
        <label className="check">
          <input type="checkbox" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />
          <span>Mostrar archivadas</span>
        </label>
      </div>

      {items === null ? (
        <p className="muted">Cargando…</p>
      ) : items.length === 0 ? (
        <div className="empty card">
          <p>No hay plantillas{search ? ' que coincidan' : ''}.</p>
          {!search && (
            <button type="button" className="primary" onClick={() => setCreating(true)}>
              Crear la primera
            </button>
          )}
        </div>
      ) : (
        <div className="table-wrap card">
          <table>
            <thead>
              <tr>
                <th>Nombre</th>
                <th>Estado</th>
                <th>Versión</th>
                <th>Modificada</th>
                <th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {items.map((t) => (
                <tr key={t.id}>
                  <td>
                    <button type="button" className="link strong" onClick={() => navigate(`/templates/${t.id}`)} disabled={t.status === 'Archived'}>
                      {t.name}
                    </button>
                    {t.description && <div className="muted small">{t.description}</div>}
                  </td>
                  <td>
                    <StatusBadge status={t.status} />
                  </td>
                  <td className="numeric">
                    v{t.currentVersion}
                    {t.publishedVersion ? <span className="muted small"> · publicada v{t.publishedVersion}</span> : null}
                  </td>
                  <td className="muted">{formatDate(t.updatedAt)}</td>
                  <td className="actions">
                    {t.status !== 'Archived' && (
                      <>
                        <button type="button" onClick={() => navigate(`/templates/${t.id}`)}>
                          Editar
                        </button>
                        <button type="button" onClick={() => setEmbedFor(t)}>
                          Incrustar
                        </button>
                        <button type="button" className="danger-text" onClick={() => archive(t)}>
                          Archivar
                        </button>
                      </>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {creating && (
        <NewTemplateModal
          onClose={() => setCreating(false)}
          onCreated={(id) => navigate(`/templates/${id}`)}
        />
      )}
      {embedFor && <EmbedModal template={embedFor} onClose={() => setEmbedFor(null)} />}
    </section>
  );
}

/** Nombres de la galería de plantillas incluidas. */
const BUILT_IN: Record<string, { label: string; description: string }> = {
  'cfdi-factura': { label: 'Factura CFDI', description: 'Ingreso o traslado, con conceptos, impuestos, QR y timbre.' },
  'cfdi-nota-credito': { label: 'Nota de crédito CFDI', description: 'Egreso, con los CFDI relacionados.' },
  'cfdi-pago': { label: 'Complemento de pago', description: 'Pagos 2.0: pagos recibidos y documentos relacionados.' },
  'cfdi-nomina': { label: 'Recibo de nómina', description: 'Nómina 1.2: empleado, percepciones, deducciones y neto.' },
  'cfdi-traslado': { label: 'Comprobante de traslado', description: 'Traslado de mercancías: cantidades y descripción, sin precios (total $0).' }
};

export function StatusBadge({ status }: { status: TemplateSummary['status'] }) {
  const labels = { Draft: 'Borrador', Published: 'Publicada', Archived: 'Archivada' };
  return <span className={`badge ${status.toLowerCase()}`}>{labels[status]}</span>;
}

function NewTemplateModal({ onClose, onCreated }: { onClose: () => void; onCreated: (id: string) => void }) {
  const [name, setName] = useState('');
  const [start, setStart] = useState('blank');
  const [builtIn, setBuiltIn] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api.builtIn().then(setBuiltIn).catch(() => setBuiltIn([]));
  }, []);

  const create = async () => {
    setBusy(true);
    setError(null);
    try {
      const created =
        start === 'blank'
          ? await api.templates.create(name.trim(), emptyDefinition(), { titulo: 'Documento de prueba' })
          : await api.templates.fromBuiltIn(start, name.trim());
      onCreated(created.id);
    } catch (e) {
      setError(errorText(e));
      setBusy(false);
    }
  };

  return (
    <Modal
      title="Nueva plantilla"
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cancelar
          </button>
          <button type="button" className="primary" onClick={create} disabled={busy || !name.trim()}>
            {busy ? 'Creando…' : 'Crear y abrir'}
          </button>
        </>
      }
    >
      <Field label="Nombre">
        <input type="text" value={name} onChange={(e) => setName(e.target.value)} autoFocus maxLength={200} />
      </Field>
      <fieldset className="choice-list">
        <legend className="field-label">Empezar con</legend>
        <label className={`choice ${start === 'blank' ? 'selected' : ''}`}>
          <input type="radio" name="start" checked={start === 'blank'} onChange={() => setStart('blank')} />
          <span>
            <strong>En blanco</strong>
            <span className="muted small">Carta, con encabezado y una sección de cuerpo.</span>
          </span>
        </label>
        {builtIn.map((b) => (
          <label key={b} className={`choice ${start === b ? 'selected' : ''}`}>
            <input type="radio" name="start" checked={start === b} onChange={() => setStart(b)} />
            <span>
              <strong>{BUILT_IN[b]?.label ?? b}</strong>
              <span className="muted small">{BUILT_IN[b]?.description ?? 'Plantilla incluida, con datos de prueba.'}</span>
            </span>
          </label>
        ))}
      </fieldset>
      <ErrorBanner message={error} />
    </Modal>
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

function CopyBox({ value }: { value: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    } catch {
      // Sin permiso de portapapeles: el texto se puede seleccionar a mano.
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

// ---------------- API keys ----------------

function ApiKeys() {
  const [keys, setKeys] = useState<ApiKeyInfo[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<CreatedApiKey | null>(null);

  const load = useCallback(() => {
    api.keys.list().then(setKeys).catch((e) => setError(errorText(e)));
  }, []);

  useEffect(load, [load]);

  const revoke = async (key: ApiKeyInfo) => {
    if (!confirm(`¿Revocar "${key.name}"? Las aplicaciones que la usan dejarán de funcionar de inmediato.`)) return;
    try {
      await api.keys.revoke(key.id);
      load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  const regenerate = async (key: ApiKeyInfo) => {
    if (!confirm(`¿Regenerar "${key.name}"? La key actual deja de funcionar y se emite otra.`)) return;
    try {
      setCreated(await api.keys.regenerate(key.id));
      load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <section>
      <div className="section-head">
        <h1>API keys</h1>
        <button type="button" className="primary" onClick={() => setCreating(true)}>
          Nueva API key
        </button>
      </div>
      <p className="muted">
        Las aplicaciones usan una API key en el header <code>X-API-Key</code>. Revocar una key también cierra las sesiones del editor
        abiertas con ella.
      </p>
      <ErrorBanner message={error} onClose={() => setError(null)} />

      {keys === null ? (
        <p className="muted">Cargando…</p>
      ) : (
        <div className="table-wrap card">
          <table>
            <thead>
              <tr>
                <th>Nombre</th>
                <th>Key</th>
                <th>Creada</th>
                <th>Último uso</th>
                <th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {keys.map((k) => (
                <tr key={k.id} className={k.revokedAt ? 'revoked' : undefined}>
                  <td className="strong">{k.name}</td>
                  <td className="mono">{k.display}</td>
                  <td className="muted">{formatDate(k.createdAt)}</td>
                  <td className="muted">{k.revokedAt ? `Revocada ${formatDate(k.revokedAt)}` : formatDate(k.lastUsedAt)}</td>
                  <td className="actions">
                    {!k.revokedAt && (
                      <>
                        <button type="button" onClick={() => regenerate(k)}>
                          Regenerar
                        </button>
                        <button type="button" className="danger-text" onClick={() => revoke(k)}>
                          Revocar
                        </button>
                      </>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {creating && (
        <NewKeyModal
          onClose={() => setCreating(false)}
          onCreated={(k) => {
            setCreating(false);
            setCreated(k);
            load();
          }}
        />
      )}
      {created && (
        <Modal title="Guarda la API key" onClose={() => setCreated(null)} footer={<button type="button" className="primary" onClick={() => setCreated(null)}>Ya la guardé</button>}>
          <p className="banner warning">Esta es la única vez que se muestra. Si se pierde, hay que regenerarla.</p>
          <Field label={created.apiKey.name}>
            <CopyBox value={created.key} />
          </Field>
        </Modal>
      )}
    </section>
  );
}

function NewKeyModal({ onClose, onCreated }: { onClose: () => void; onCreated: (key: CreatedApiKey) => void }) {
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const create = async () => {
    setBusy(true);
    try {
      onCreated(await api.keys.create(name.trim()));
    } catch (e) {
      setError(errorText(e));
      setBusy(false);
    }
  };

  return (
    <Modal
      title="Nueva API key"
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose}>
            Cancelar
          </button>
          <button type="button" className="primary" onClick={create} disabled={busy || !name.trim()}>
            Crear
          </button>
        </>
      }
    >
      <Field label="Nombre" hint="Para reconocerla, por ejemplo el sistema que la va a usar.">
        <input type="text" value={name} onChange={(e) => setName(e.target.value)} autoFocus maxLength={100} />
      </Field>
      <ErrorBanner message={error} />
    </Modal>
  );
}
