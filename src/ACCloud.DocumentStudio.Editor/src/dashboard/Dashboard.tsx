import { useCallback, useEffect, useState } from 'react';
import { api } from '../api';
import type { Navigate } from '../App';
import type { ApiKeyInfo, CreatedApiKey, SessionInfo } from '../types';
import { ErrorBanner, Field, formatDate, Modal } from '../ui/Fields';
import { Home, type DashboardTab } from './Home';
import { CopyBox, errorText } from './shared';
import { Templates } from './Templates';

interface Props {
  session: SessionInfo;
  navigate: Navigate;
  onLogout: () => void;
}

export function Dashboard({ session, navigate, onLogout }: Props) {
  const [tab, setTab] = useState<DashboardTab>('home');

  const content =
    tab === 'home' ? (
      <Home navigate={navigate} onTab={setTab} />
    ) : tab === 'templates' ? (
      <Templates navigate={navigate} onTab={setTab} />
    ) : (
      <ApiKeys />
    );

  return (
    <div className="dashboard">
      <header className="topbar">
        <div className="brand">
          <span className="brand-mark" aria-hidden="true" />
          <span>DocumentStudio</span>
        </div>
        <nav className="tabs" aria-label="Secciones">
          <button type="button" className={tab === 'home' ? 'active' : ''} onClick={() => setTab('home')}>
            Inicio
          </button>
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
      <main className="dashboard-main">{content}</main>
    </div>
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
