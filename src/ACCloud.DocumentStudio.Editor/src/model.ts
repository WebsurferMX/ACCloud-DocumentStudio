import type { ElementType, PageDefinition, Section, TemplateDefinition, TemplateElement } from './types';

/** Píxeles por milímetro a zoom 100 % (96 dpi). */
export const PX_PER_MM = 96 / 25.4;

/** Milímetros por punto tipográfico. */
export const MM_PER_PT = 25.4 / 72;

/** Dónde vive una banda: encabezado, pie o una sección del cuerpo. */
export type BandKey = 'header' | 'footer' | number;

export interface Selection {
  band: BandKey;
  /** Índice del elemento dentro de la banda; null = la banda misma. */
  element: number | null;
}

/** Igual que PageSizes.cs. */
export function pageSize(page: PageDefinition): { width: number; height: number } {
  const sizes: Record<string, [number, number]> = {
    letter: [215.9, 279.4],
    carta: [215.9, 279.4],
    legal: [215.9, 355.6],
    oficio: [215.9, 355.6],
    a4: [210, 297],
    a5: [148, 210]
  };

  const preset = page.size ? sizes[page.size.trim().toLowerCase()] : undefined;
  if (!preset) {
    return { width: page.width, height: page.height };
  }

  const [width, height] = preset;
  return page.orientation?.toLowerCase() === 'landscape' ? { width: height, height: width } : { width, height };
}

export function contentWidth(page: PageDefinition): number {
  return Math.max(10, pageSize(page).width - page.margin.left - page.margin.right);
}

/** Altura con la que se dibuja: la fija, o hasta el elemento más bajo si es 0. */
export function bandHeight(section: Section): number {
  if (section.height > 0) {
    return section.height;
  }
  const bottom = Math.max(0, ...section.elements.map((e) => e.y + e.height));
  return Math.max(bottom, 8);
}

export function getBand(definition: TemplateDefinition, key: BandKey): Section | null {
  if (key === 'header') return definition.header ?? null;
  if (key === 'footer') return definition.footer ?? null;
  return definition.sections[key] ?? null;
}

export function bandLabel(definition: TemplateDefinition, key: BandKey): string {
  if (key === 'header') return 'Encabezado';
  if (key === 'footer') return 'Pie de página';
  const section = definition.sections[key];
  return section?.name?.trim() || `Sección ${key + 1}`;
}

export function bandKeys(definition: TemplateDefinition): BandKey[] {
  const keys: BandKey[] = [];
  if (definition.header) keys.push('header');
  definition.sections.forEach((_, index) => keys.push(index));
  if (definition.footer) keys.push('footer');
  return keys;
}

export function clone<T>(value: T): T {
  return structuredClone(value);
}

export function emptySection(name?: string): Section {
  return { name: name ?? null, height: 30, dataSource: null, visibleIf: null, elements: [] };
}

export function emptyDefinition(): TemplateDefinition {
  return {
    page: { size: 'letter', orientation: 'portrait', width: 215.9, height: 279.4, margin: { top: 10, right: 10, bottom: 10, left: 10 } },
    header: emptySection('Encabezado'),
    sections: [emptySection('Cuerpo')],
    footer: null,
    elements: []
  };
}

/** Resolución de las plantillas de imagen: a 96 dpi, 1 px = 25.4 / 96 mm. */
export const IMAGE_DPI = 96;

export const pxToMm = (px: number) => Math.round(((px * 25.4) / IMAGE_DPI) * 1000) / 1000;

export const mmToPx = (mm: number) => Math.round((mm / 25.4) * IMAGE_DPI);

export const isImage = (definition: TemplateDefinition) => definition.kind === 'image';

/** Tamaños habituales de imagen, en píxeles. */
export const IMAGE_PRESETS: { label: string; width: number; height: number }[] = [
  { label: 'Post cuadrado', width: 1080, height: 1080 },
  { label: 'Post vertical (4:5)', width: 1080, height: 1350 },
  { label: 'Historia (9:16)', width: 1080, height: 1920 },
  { label: 'Banner horizontal (16:9)', width: 1600, height: 900 },
  { label: 'Enlace compartido', width: 1200, height: 630 },
  { label: 'Certificado (A4 horizontal)', width: 2000, height: 1414 }
];

/** Plantilla de imagen en blanco: sin márgenes y una sola sección del alto de la imagen. */
export function emptyImageDefinition(widthPx: number, heightPx: number): TemplateDefinition {
  const width = pxToMm(widthPx);
  const height = pxToMm(heightPx);
  return {
    kind: 'image',
    page: { size: null, orientation: 'portrait', width, height, margin: { top: 0, right: 0, bottom: 0, left: 0 } },
    header: null,
    sections: [{ ...emptySection('Diseño'), height }],
    footer: null,
    elements: []
  };
}

/**
 * Cambia el tamaño de una plantilla de imagen. Si es de una sola sección
 * (como las creadas en blanco), su alto sigue al de la imagen.
 */
export function resizeImage(definition: TemplateDefinition, widthPx: number, heightPx: number): TemplateDefinition {
  const width = pxToMm(widthPx);
  const height = pxToMm(heightPx);
  const single = !definition.header && !definition.footer && definition.sections.length === 1;
  return {
    ...definition,
    page: { ...definition.page, size: null, width, height },
    sections: single ? [{ ...definition.sections[0], height }] : definition.sections
  };
}

/**
 * Deja la definición lista para editar: arreglos presentes, y los elementos del
 * formato anterior (sin sección) pasados a la primera sección, como los trata la API.
 */
export function normalize(definition: TemplateDefinition): { definition: TemplateDefinition; migrated: boolean } {
  const result = clone(definition);
  result.sections ??= [];
  result.elements ??= [];
  result.page ??= emptyDefinition().page;
  result.page.margin ??= { top: 10, right: 10, bottom: 10, left: 10 };

  for (const section of [result.header, ...result.sections, result.footer]) {
    if (section) section.elements ??= [];
  }

  let migrated = false;
  if (result.elements.length > 0) {
    result.sections.unshift({ ...emptySection('Contenido'), height: 0, elements: result.elements });
    result.elements = [];
    migrated = true;
  }

  if (result.sections.length === 0) {
    result.sections.push(emptySection('Cuerpo'));
  }

  return { definition: result, migrated };
}

let counter = 0;

export function newElement(type: ElementType, x: number, y: number): TemplateElement {
  counter += 1;
  const base = { id: `${type}_${Date.now().toString(36)}${counter}`, x, y, zIndex: 0, visible: true, visibleIf: null };

  switch (type) {
    case 'text':
      return {
        ...base, type, width: 60, height: 6, value: 'Texto', fontSize: 10, bold: false, italic: false,
        color: '#000000', backgroundColor: null, align: 'left', verticalAlign: 'top', fontFamily: null, wrapAnywhere: false
      };
    case 'image':
      return { ...base, type, width: 30, height: 20, source: '', fit: 'contain' };
    case 'line':
      return { ...base, type, width: 60, height: 0, color: '#000000', thickness: 1 };
    case 'rect':
      return { ...base, type, width: 40, height: 20, borderColor: '#000000', borderWidth: 0.75, fillColor: null, cornerRadius: 0 };
    case 'qr':
      return { ...base, type, width: 25, height: 25, value: '{{data.qrUrl}}' };
    case 'barcode':
      return { ...base, type, width: 50, height: 12, value: '{{data.folio}}', format: 'code128' };
  }
}

export const ELEMENT_LABELS: Record<ElementType, string> = {
  text: 'Texto',
  image: 'Imagen',
  line: 'Línea',
  rect: 'Rectángulo',
  qr: 'Código QR',
  barcode: 'Código de barras'
};

export function round(value: number, step = 0.1): number {
  return Math.round(value / step) * step;
}

// ---- Campos de los datos de prueba ----

export interface FieldNode {
  /** Ruta desde la raíz de data, p. ej. "emisor.rfc" o "conceptos". */
  path: string;
  name: string;
  kind: 'text' | 'number' | 'boolean' | 'object' | 'array' | 'null';
  children: FieldNode[];
  /** Solo arreglos: campos del primer elemento (se usan como row.*). */
  itemFields?: FieldNode[];
}

export function fieldTree(data: unknown, prefix = '', depth = 0): FieldNode[] {
  if (!data || typeof data !== 'object' || Array.isArray(data) || depth > 6) {
    return [];
  }

  return Object.entries(data as Record<string, unknown>).map(([name, value]) => {
    const path = prefix ? `${prefix}.${name}` : name;

    if (Array.isArray(value)) {
      return { path, name, kind: 'array', children: [], itemFields: fieldTree(value[0], '', depth + 1) };
    }

    if (value !== null && typeof value === 'object') {
      return { path, name, kind: 'object', children: fieldTree(value, path, depth + 1) };
    }

    const kind = value === null ? 'null' : typeof value === 'number' ? 'number' : typeof value === 'boolean' ? 'boolean' : 'text';
    return { path, name, kind, children: [] };
  });
}

/** Quita "data." y llaves de un dataSource para compararlo con una ruta. */
export function dataSourcePath(dataSource?: string | null): string {
  return (dataSource ?? '').replace(/[{}\s]/g, '').replace(/^data\./, '');
}
