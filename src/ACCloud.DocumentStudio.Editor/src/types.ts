// Tipos del JSON de plantilla. Reflejan TemplateEngine/Models (C#) con nombres
// en camelCase, que es como los serializa la API. Medidas en mm; fuentes en pt.

export type ElementType = 'text' | 'image' | 'line' | 'rect' | 'qr' | 'barcode';

interface ElementBase {
  type: ElementType;
  id?: string | null;
  x: number;
  y: number;
  width: number;
  height: number;
  zIndex: number;
  visible: boolean;
  visibleIf?: string | null;
}

export interface TextElement extends ElementBase {
  type: 'text';
  value: string;
  fontSize: number;
  bold: boolean;
  italic: boolean;
  color: string;
  backgroundColor?: string | null;
  align: 'left' | 'center' | 'right';
  verticalAlign: 'top' | 'middle' | 'bottom';
  fontFamily?: string | null;
  wrapAnywhere: boolean;
}

export interface ImageElement extends ElementBase {
  type: 'image';
  source: string;
  fit: 'contain' | 'fill' | 'width' | 'height';
}

export interface LineElement extends ElementBase {
  type: 'line';
  color: string;
  thickness: number;
}

export interface RectElement extends ElementBase {
  type: 'rect';
  borderColor?: string | null;
  borderWidth: number;
  fillColor?: string | null;
  cornerRadius: number;
}

export interface QrElement extends ElementBase {
  type: 'qr';
  value: string;
}

export interface BarcodeElement extends ElementBase {
  type: 'barcode';
  value: string;
  format: string;
}

export type TemplateElement = TextElement | ImageElement | LineElement | RectElement | QrElement | BarcodeElement;

export interface Section {
  name?: string | null;
  /** 0 = automática (hasta el elemento más bajo). */
  height: number;
  dataSource?: string | null;
  visibleIf?: string | null;
  elements: TemplateElement[];
}

export interface Margin {
  top: number;
  right: number;
  bottom: number;
  left: number;
}

export interface PageDefinition {
  size?: string | null;
  orientation?: string | null;
  width: number;
  height: number;
  margin: Margin;
  /** Imagen de fondo (PNG/JPG) a página completa: URL, data URI o base64. */
  background?: string | null;
  /** PDF de fondo (formato oficial); solo se ve en la salida PDF. */
  backgroundPdf?: string | null;
}

export interface TemplateDefinition {
  /** document (por defecto, salida PDF) | image (tamaño en píxeles a 96 dpi, salida PNG). */
  kind?: 'document' | 'image' | null;
  page: PageDefinition;
  header?: Section | null;
  sections: Section[];
  footer?: Section | null;
  /** Formato anterior a las secciones; el editor lo pasa a la primera sección. */
  elements: TemplateElement[];
}

// ---- Respuestas de la API ----

export interface TemplateSummary {
  id: string;
  name: string;
  description?: string | null;
  status: 'Draft' | 'Published' | 'Archived';
  currentVersion: number;
  publishedVersion?: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface TemplateDetail extends TemplateSummary {
  definition: TemplateDefinition;
  sampleData?: unknown;
}

export interface TemplateVersionSummary {
  version: number;
  comment?: string | null;
  createdAt: string;
  isCurrent: boolean;
  isPublished: boolean;
}

export interface TemplateVersion extends TemplateVersionSummary {
  templateId: string;
  definition: TemplateDefinition;
  sampleData?: unknown;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface SessionInfo {
  kind: 'apiKey' | 'workspace' | 'template';
  templateId?: string | null;
  expiresAt?: string | null;
  workspaceId: string;
  workspaceName: string;
}

export interface EditorSession {
  token: string;
  scope: 'workspace' | 'template';
  templateId?: string | null;
  expiresAt: string;
  editorUrl: string;
}

export interface ApiKeyInfo {
  id: string;
  name: string;
  display: string;
  createdAt: string;
  lastUsedAt?: string | null;
  revokedAt?: string | null;
}

export interface BuiltInTemplateInfo {
  name: string;
  label: string;
  category: string;
  description?: string | null;
  kind: 'document' | 'image';
  widthMm: number;
  heightMm: number;
  widthPx?: number | null;
  heightPx?: number | null;
}

export interface ImportedTemplate {
  template: TemplateDetail;
  warnings: string[];
  slideCount: number;
}

export interface DocumentJob {
  id: string;
  kind: 'Render' | 'Merge';
  status: 'Queued' | 'Running' | 'Succeeded' | 'Failed';
  templateId?: string | null;
  createdAt: string;
  startedAt?: string | null;
  completedAt?: string | null;
  error?: string | null;
  result?: {
    url: string;
    fileName: string;
    contentType: string;
    size: number;
    expiresAt: string;
  } | null;
}

export interface CreatedApiKey {
  apiKey: ApiKeyInfo;
  key: string;
}
