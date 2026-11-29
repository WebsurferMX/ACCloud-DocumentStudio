import type {
  ApiKeyInfo,
  BuiltInTemplateInfo,
  CreatedApiKey,
  DocumentJob,
  EditorSession,
  ImportedTemplate,
  Paged,
  SessionInfo,
  TemplateDefinition,
  TemplateDetail,
  TemplateSummary,
  TemplateVersion,
  TemplateVersionSummary
} from './types';

// El token de sesión vive en sessionStorage: se borra al cerrar la pestaña y no
// se comparte con otras. La API key nunca se guarda en el navegador.
const TOKEN_KEY = 'documentstudio.session';

export const UNAUTHORIZED_EVENT = 'documentstudio:unauthorized';

export function getToken(): string | null {
  try {
    return sessionStorage.getItem(TOKEN_KEY);
  } catch {
    return memoryToken;
  }
}

let memoryToken: string | null = null;

export function setToken(token: string | null): void {
  memoryToken = token;
  try {
    if (token) {
      sessionStorage.setItem(TOKEN_KEY, token);
    } else {
      sessionStorage.removeItem(TOKEN_KEY);
    }
  } catch {
    // Sin sessionStorage (iframe con almacenamiento bloqueado): queda en memoria.
  }
}

/** Toma el token del fragmento (#token=…) y lo quita de la barra de direcciones. */
export function takeTokenFromHash(): void {
  const match = /(?:^#|&)token=([^&]+)/.exec(window.location.hash);
  if (match) {
    setToken(decodeURIComponent(match[1]));
    history.replaceState(null, '', window.location.pathname + window.location.search);
  }
}

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

interface RequestOptions {
  body?: unknown;
  /** Formulario multipart (archivos); el navegador pone el Content-Type con su boundary. */
  form?: FormData;
  apiKey?: string;
}

async function send(method: string, path: string, options: RequestOptions = {}): Promise<Response> {
  const headers: Record<string, string> = {};
  const token = getToken();

  if (options.apiKey) {
    headers['X-API-Key'] = options.apiKey;
  } else if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }

  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers,
      body: options.form ?? (options.body === undefined ? undefined : JSON.stringify(options.body))
    });
  } catch {
    throw new ApiError(0, 'No se pudo conectar con la API.');
  }

  if (!response.ok) {
    let message = `Error ${response.status}`;
    try {
      const problem = await response.json();
      message = problem.detail || problem.title || message;
    } catch {
      // Respuesta sin ProblemDetails.
    }

    if (response.status === 401 && !options.apiKey) {
      window.dispatchEvent(new Event(UNAUTHORIZED_EVENT));
    }

    throw new ApiError(response.status, message);
  }

  return response;
}

async function json<T>(method: string, path: string, options?: RequestOptions): Promise<T> {
  const response = await send(method, path, options);
  return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
}

export interface PreviewResult {
  url: string;
  totalPages: number;
}

export const api = {
  session: () => json<SessionInfo>('GET', '/api/v1/editor/session'),

  /** Cambia la API key por una sesión de workspace (la key no se guarda). */
  login: (apiKey: string) =>
    json<EditorSession>('POST', '/api/v1/editor-sessions', { apiKey, body: { expiresInMinutes: 480 } }),

  createTemplateSession: (templateId: string, expiresInMinutes = 60) =>
    json<EditorSession>('POST', '/api/v1/editor-sessions', { body: { templateId, expiresInMinutes } }),

  templates: {
    list: (search: string, includeArchived: boolean) =>
      json<Paged<TemplateSummary>>(
        'GET',
        `/api/v1/templates?pageSize=100&includeArchived=${includeArchived}&search=${encodeURIComponent(search)}`
      ),
    get: (id: string) => json<TemplateDetail>('GET', `/api/v1/templates/${id}`),
    create: (name: string, definition: TemplateDefinition, sampleData: unknown, description?: string | null) =>
      json<TemplateDetail>('POST', '/api/v1/templates', { body: { name, description, definition, sampleData } }),
    fromBuiltIn: (builtIn: string, name: string) =>
      json<TemplateDetail>('POST', '/api/v1/templates/from-builtin', { body: { builtIn, name } }),
    update: (
      id: string,
      body: { name?: string; definition?: TemplateDefinition; sampleData?: unknown; comment?: string }
    ) => json<TemplateDetail>('PUT', `/api/v1/templates/${id}`, { body }),
    archive: (id: string) => json<void>('DELETE', `/api/v1/templates/${id}`),
    publish: (id: string, version: number) =>
      json<TemplateSummary>('POST', `/api/v1/templates/${id}/publish`, { body: { version } }),
    unpublish: (id: string) => json<TemplateSummary>('POST', `/api/v1/templates/${id}/unpublish`),
    versions: (id: string) => json<TemplateVersionSummary[]>('GET', `/api/v1/templates/${id}/versions`),
    version: (id: string, version: number) =>
      json<TemplateVersion>('GET', `/api/v1/templates/${id}/versions/${version}`),
    restore: (id: string, version: number) =>
      json<TemplateDetail>('POST', `/api/v1/templates/${id}/versions/${version}/restore`)
  },

  builtIn: () => json<string[]>('GET', '/api/templates/builtin'),

  /** Galería: nombre visible, categoría, tipo y tamaño de cada plantilla incluida. */
  catalog: () => json<BuiltInTemplateInfo[]>('GET', '/api/templates/builtin/catalog'),
  builtInDefinition: (name: string) => json<TemplateDefinition>('GET', `/api/templates/builtin/${encodeURIComponent(name)}`),
  builtInSample: (name: string) => json<unknown>('GET', `/api/templates/builtin/${encodeURIComponent(name)}/sample-data`),

  /** Crea una plantilla desde el enlace de vista pública de un diseño de Canva (vía no oficial). */
  importCanvaLink: (body: { url: string; name?: string; kind: 'image' | 'document'; page: number; bindTexts: boolean }) =>
    json<ImportedTemplate>('POST', '/api/v1/templates/import/canva-link', { body }),

  /** Crea una plantilla a partir de una diapositiva de un .pptx (p. ej. un diseño de Canva). */
  importPptx: (file: File, options: { name: string; kind: 'image' | 'document'; slide: number; bindTexts: boolean }) => {
    const form = new FormData();
    form.append('file', file);
    form.append('name', options.name);
    form.append('kind', options.kind);
    form.append('slide', String(options.slide));
    form.append('bindTexts', String(options.bindTexts));
    return json<ImportedTemplate>('POST', '/api/v1/templates/import/pptx', { form });
  },

  /** Trabajos asíncronos recientes del workspace, del más nuevo al más viejo. */
  jobs: (limit = 10) => json<DocumentJob[]>('GET', `/api/v1/jobs?limit=${limit}`),

  keys: {
    list: () => json<ApiKeyInfo[]>('GET', '/api/v1/api-keys'),
    create: (name: string) => json<CreatedApiKey>('POST', '/api/v1/api-keys', { body: { name } }),
    revoke: (id: string) => json<void>('DELETE', `/api/v1/api-keys/${id}`),
    regenerate: (id: string) => json<CreatedApiKey>('POST', `/api/v1/api-keys/${id}/regenerate`)
  },

  /** PNG de una página. Quien llama libera la URL con URL.revokeObjectURL. */
  async preview(definition: TemplateDefinition, data: unknown, page: number, dpi = 110): Promise<PreviewResult> {
    const response = await send('POST', '/api/v1/preview', { body: { definition, data, page, dpi } });
    const blob = await response.blob();
    return {
      url: URL.createObjectURL(blob),
      totalPages: Number(response.headers.get('X-Total-Pages') ?? '1')
    };
  },

  async previewPdf(definition: TemplateDefinition, data: unknown): Promise<string> {
    const response = await send('POST', '/api/v1/preview', { body: { definition, data, format: 'pdf' } });
    return URL.createObjectURL(await response.blob());
  }
};
