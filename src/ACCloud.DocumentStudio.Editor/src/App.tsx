import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, ApiError, getToken, setToken, UNAUTHORIZED_EVENT } from './api';
import { Dashboard } from './dashboard/Dashboard';
import { EditorPage } from './editor/EditorPage';
import type { SessionInfo } from './types';

const BASE = '/editor';

export type Navigate = (path: string) => void;

function currentRoute(): { page: 'dashboard' } | { page: 'template'; id: string } {
  const path = window.location.pathname.replace(/\/+$/, '');
  const match = /\/editor\/templates\/([0-9a-fA-F-]{36})$/.exec(path);
  return match ? { page: 'template', id: match[1] } : { page: 'dashboard' };
}

export function App() {
  const [route, setRoute] = useState(currentRoute);
  const [session, setSession] = useState<SessionInfo | null>(null);
  const [state, setState] = useState<'loading' | 'login' | 'ready' | 'expired'>(getToken() ? 'loading' : 'login');

  const navigate: Navigate = useCallback((path) => {
    history.pushState(null, '', `${BASE}${path}`);
    setRoute(currentRoute());
  }, []);

  useEffect(() => {
    const onPop = () => setRoute(currentRoute());
    const onUnauthorized = () => {
      const wasLoggedIn = getToken() !== null;
      setToken(null);
      setState(wasLoggedIn ? 'expired' : 'login');
    };

    window.addEventListener('popstate', onPop);
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => {
      window.removeEventListener('popstate', onPop);
      window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    };
  }, []);

  useEffect(() => {
    if (state !== 'loading') return;

    api
      .session()
      .then((info) => {
        setSession(info);
        setState('ready');

        // Una sesión de plantilla siempre abre su plantilla.
        if (info.kind === 'template' && info.templateId && currentRoute().page !== 'template') {
          navigate(`/templates/${info.templateId}`);
        }
      })
      .catch(() => {
        setToken(null);
        setState('expired');
      });
  }, [state, navigate]);

  const logout = () => {
    setToken(null);
    setSession(null);
    setState('login');
    navigate('/');
  };

  if (state === 'loading') {
    return <div className="center-screen muted">Cargando…</div>;
  }

  if (state === 'login' || state === 'expired') {
    return (
      <Login
        expired={state === 'expired'}
        onLoggedIn={() => setState('loading')}
      />
    );
  }

  const embedded = session!.kind === 'template';

  if (route.page === 'template') {
    return <EditorPage key={route.id} templateId={route.id} session={session!} navigate={navigate} embedded={embedded} />;
  }

  if (embedded) {
    return <div className="center-screen muted">Esta sesión solo permite editar su plantilla.</div>;
  }

  return <Dashboard session={session!} navigate={navigate} onLogout={logout} />;
}

function Login({ expired, onLoggedIn }: { expired: boolean; onLoggedIn: () => void }) {
  const [apiKey, setApiKey] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);

    try {
      // La key solo se usa para pedir una sesión; no se guarda.
      const session = await api.login(apiKey.trim());
      setToken(session.token);
      setApiKey('');
      onLoggedIn();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo iniciar sesión.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="center-screen">
      <form className="login card" onSubmit={submit}>
        <div className="brand">
          <span className="brand-mark" aria-hidden="true" />
          <span>DocumentStudio</span>
        </div>
        <h1>Entrar al editor</h1>
        {expired && <p className="banner warning">La sesión venció o fue revocada. Vuelve a entrar.</p>}
        <p className="muted">
          Escribe una API key del workspace. Se cambia por una sesión de 8 horas y no se guarda en el navegador.
        </p>
        <label className="field">
          <span className="field-label">API key</span>
          <input
            type="password"
            autoComplete="off"
            className="mono"
            placeholder="dsk_…"
            value={apiKey}
            onChange={(e) => setApiKey(e.target.value)}
            autoFocus
          />
        </label>
        {error && <p className="banner error">{error}</p>}
        <button type="submit" className="primary" disabled={busy || apiKey.trim().length === 0}>
          {busy ? 'Entrando…' : 'Entrar'}
        </button>
      </form>
    </div>
  );
}
