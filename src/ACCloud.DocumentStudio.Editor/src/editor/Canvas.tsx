import { useRef, type CSSProperties, type DragEvent, type PointerEvent as ReactPointerEvent } from 'react';
import { bandHeight, bandKeys, bandLabel, contentWidth, getBand, MM_PER_PT, pageSize, PX_PER_MM, type BandKey, type Selection } from '../model';
import type { ElementType, TemplateDefinition, TemplateElement } from '../types';
import { updateBand, updateElement } from './ops';

export const PALETTE_MIME = 'application/x-documentstudio-element';

type Handle = 'n' | 's' | 'e' | 'w' | 'ne' | 'nw' | 'se' | 'sw';

interface Props {
  definition: TemplateDefinition;
  selection: Selection | null;
  zoom: number;
  snap: boolean;
  onSelect: (selection: Selection | null) => void;
  onBegin: () => void;
  onUpdate: (change: (current: TemplateDefinition) => TemplateDefinition) => void;
  onEnd: () => void;
  onDropElement: (type: ElementType, band: BandKey, x: number, y: number) => void;
}

/**
 * Lienzo: las bandas (encabezado, secciones, pie) apiladas, a lo ancho del área
 * útil de la página. Cada elemento se mueve y se redimensiona con el puntero.
 * Lo que se ve es aproximado; la vista previa muestra el resultado exacto.
 */
export function Canvas(props: Props) {
  const { definition, zoom, onSelect } = props;
  const px = PX_PER_MM * zoom;
  const page = pageSize(definition.page);
  const width = contentWidth(definition.page);
  const background = backgroundUrl(definition.page.background);
  const hasBackground = !!definition.page.background || !!definition.page.backgroundPdf;

  return (
    <div className="canvas-scroll" onPointerDown={(e) => e.target === e.currentTarget && onSelect(null)}>
      {definition.page.backgroundPdf && (
        <p className="canvas-note" style={{ width: page.width * px }}>
          Esta plantilla usa un PDF de fondo: no se muestra en el lienzo ni en la vista previa PNG. Usa “Abrir PDF” en la vista previa para verlo.
        </p>
      )}
      <div
        className={`page ${hasBackground ? 'has-background' : ''}`}
        style={{
          backgroundImage: background ? `url("${background}")` : undefined,
          // Tamaño de una página exacta (no de la caja, que crece si el contenido pasa de una página).
          backgroundSize: background ? `${page.width * px}px ${page.height * px}px` : undefined,
          minHeight: hasBackground ? page.height * px : undefined,
          width: page.width * px,
          paddingLeft: definition.page.margin.left * px,
          paddingRight: definition.page.margin.right * px,
          paddingTop: definition.page.margin.top * px,
          paddingBottom: definition.page.margin.bottom * px
        }}
        onPointerDown={(e) => e.target === e.currentTarget && onSelect(null)}
      >
        {bandKeys(definition).map((key) => (
          <Band key={String(key)} {...props} bandKey={key} width={width} px={px} />
        ))}
      </div>
    </div>
  );
}

function Band(props: Props & { bandKey: BandKey; width: number; px: number }) {
  const { definition, bandKey, width, px, selection, onSelect, onBegin, onUpdate, onEnd, onDropElement, snap } = props;
  const section = getBand(definition, bandKey)!;
  const height = bandHeight(section);
  const ref = useRef<HTMLDivElement>(null);
  const bandSelected = selection?.band === bandKey && selection.element === null;
  const step = snap ? 1 : 0.1;

  const onDrop = (event: DragEvent) => {
    const type = event.dataTransfer.getData(PALETTE_MIME) as ElementType;
    if (!type || !ref.current) return;
    event.preventDefault();
    const rect = ref.current.getBoundingClientRect();
    onDropElement(type, bandKey, snapTo((event.clientX - rect.left) / px, step), snapTo((event.clientY - rect.top) / px, step));
  };

  const startHeightDrag = (event: ReactPointerEvent) => {
    event.stopPropagation();
    event.preventDefault();
    const startY = event.clientY;
    const start = height;
    onSelect({ band: bandKey, element: null });
    onBegin();

    track(
      (e) => {
        const next = Math.max(2, snapTo(start + (e.clientY - startY) / px, step));
        onUpdate((d) => updateBand(d, bandKey, (s) => ({ ...s, height: next })));
      },
      onEnd
    );
  };

  const ordered = section.elements.map((element, index) => ({ element, index })).sort((a, b) => a.element.zIndex - b.element.zIndex);

  return (
    <div className={`band-wrap ${bandKey === 'header' || bandKey === 'footer' ? 'fixed-band' : ''}`}>
      <div className="band-tag" onPointerDown={() => onSelect({ band: bandKey, element: null })}>
        <span>{bandLabel(definition, bandKey)}</span>
        {section.dataSource && <span className="tag-repeat" title="Se repite por cada elemento del arreglo">↻ {section.dataSource}</span>}
        {section.height === 0 && <span className="tag-auto">altura auto</span>}
      </div>
      <div
        ref={ref}
        className={`band ${bandSelected ? 'selected' : ''}`}
        style={{ width: width * px, height: height * px, backgroundSize: `${5 * px}px ${5 * px}px` }}
        onPointerDown={(e) => e.target === e.currentTarget && onSelect({ band: bandKey, element: null })}
        onDragOver={(e) => e.dataTransfer.types.includes(PALETTE_MIME) && e.preventDefault()}
        onDrop={onDrop}
      >
        {ordered.map(({ element, index }) => (
          <ElementBox
            key={index}
            element={element}
            px={px}
            step={step}
            bandWidth={width}
            selected={selection?.band === bandKey && selection.element === index}
            onSelect={() => onSelect({ band: bandKey, element: index })}
            onBegin={onBegin}
            onChange={(patch) => onUpdate((d) => updateElement(d, bandKey, index, patch))}
            onEnd={onEnd}
          />
        ))}
        <div className="band-resize" title="Arrastra para cambiar la altura de la sección" onPointerDown={startHeightDrag} />
      </div>
    </div>
  );
}

function ElementBox(props: {
  element: TemplateElement;
  px: number;
  step: number;
  bandWidth: number;
  selected: boolean;
  onSelect: () => void;
  onBegin: () => void;
  onChange: (patch: Partial<TemplateElement>) => void;
  onEnd: () => void;
}) {
  const { element, px, step, bandWidth, selected, onSelect, onBegin, onChange, onEnd } = props;
  const isLine = element.type === 'line';
  const horizontal = !isLine || element.width >= element.height;

  const startDrag = (event: ReactPointerEvent, handle: Handle | null) => {
    event.stopPropagation();
    event.preventDefault();
    onSelect();
    onBegin();

    const startX = event.clientX;
    const startY = event.clientY;
    const { x, y, width, height } = element;
    const min = isLine ? 0 : 1;

    track(
      (e) => {
        const dx = (e.clientX - startX) / px;
        const dy = (e.clientY - startY) / px;

        if (handle === null) {
          const nx = Math.min(Math.max(0, snapTo(x + dx, step)), Math.max(0, bandWidth - width));
          const ny = Math.max(0, snapTo(y + dy, step));
          onChange({ x: nx, y: ny });
          return;
        }

        let nx = x, ny = y, nw = width, nh = height;
        if (handle.includes('e')) nw = Math.max(min, snapTo(width + dx, step));
        if (handle.includes('s')) nh = Math.max(min, snapTo(height + dy, step));
        if (handle.includes('w')) {
          nx = Math.max(0, snapTo(x + dx, step));
          nw = Math.max(min, width + (x - nx));
        }
        if (handle.includes('n')) {
          ny = Math.max(0, snapTo(y + dy, step));
          nh = Math.max(min, height + (y - ny));
        }
        onChange({ x: nx, y: ny, width: nw, height: nh });
      },
      onEnd
    );
  };

  const handles: Handle[] = isLine ? (horizontal ? ['w', 'e'] : ['n', 's']) : ['nw', 'n', 'ne', 'e', 'se', 's', 'sw', 'w'];

  const box: CSSProperties = {
    left: element.x * px,
    top: element.y * px,
    width: Math.max(element.width * px, isLine && !horizontal ? 6 : 2),
    height: Math.max(element.height * px, isLine && horizontal ? 6 : 2),
    zIndex: selected ? 1000 : undefined,
    opacity: element.visible ? 1 : 0.35
  };

  return (
    <div
      className={`el el-${element.type} ${selected ? 'selected' : ''}`}
      style={box}
      onPointerDown={(e) => startDrag(e, null)}
      title={element.id ?? undefined}
    >
      <ElementContent element={element} px={px} />
      {selected &&
        handles.map((h) => <span key={h} className={`handle h-${h}`} onPointerDown={(e) => startDrag(e, h)} />)}
    </div>
  );
}

function ElementContent({ element, px }: { element: TemplateElement; px: number }) {
  switch (element.type) {
    case 'text': {
      const justify = { top: 'flex-start', middle: 'center', bottom: 'flex-end' }[element.verticalAlign] ?? 'flex-start';
      return (
        <div
          className="el-text"
          style={{
            fontSize: element.fontSize * MM_PER_PT * px,
            fontWeight: element.bold ? 700 : 400,
            fontStyle: element.italic ? 'italic' : 'normal',
            color: element.color,
            background: element.backgroundColor ?? undefined,
            textAlign: element.align,
            justifyContent: justify,
            wordBreak: element.wrapAnywhere ? 'break-all' : 'normal'
          }}
        >
          <span>{element.value || ' '}</span>
        </div>
      );
    }
    case 'line': {
      const thickness = Math.max(1, element.thickness * MM_PER_PT * px);
      const horizontal = element.width >= element.height;
      return (
        <div
          className="el-line"
          style={horizontal ? { borderTop: `${thickness}px solid ${element.color}`, top: '50%' } : { borderLeft: `${thickness}px solid ${element.color}`, left: '50%' }}
        />
      );
    }
    case 'rect':
      return (
        <div
          className="el-rect"
          style={{
            border: element.borderWidth > 0 && element.borderColor ? `${Math.max(1, element.borderWidth * MM_PER_PT * px)}px solid ${element.borderColor}` : '1px dashed #c4c9d4',
            background: element.fillColor ?? 'transparent',
            borderRadius: element.cornerRadius * px
          }}
        />
      );
    case 'image': {
      const literal = /^(https?:|data:)/.test(element.source) && !element.source.includes('{{');
      return literal ? (
        <img className="el-image" src={element.source} alt="" style={{ objectFit: element.fit === 'fill' ? 'fill' : 'contain' }} draggable={false} />
      ) : (
        <Placeholder icon="▧" label={element.source || 'Imagen'} />
      );
    }
    case 'qr':
      return <Placeholder icon="▦" label={element.value || 'QR'} />;
    case 'barcode':
      return <Placeholder icon="║▌║" label={element.value || element.format} />;
  }
}

function Placeholder({ icon, label }: { icon: string; label: string }) {
  return (
    <div className="el-placeholder">
      <span className="ph-icon" aria-hidden="true">
        {icon}
      </span>
      <span className="ph-label">{label}</span>
    </div>
  );
}

/** URL que el navegador puede mostrar; null si es una expresión o está vacío. */
function backgroundUrl(source?: string | null): string | null {
  const value = source?.trim();
  if (!value || value.includes('{{')) return null;
  if (/^(https:|data:image\/)/i.test(value)) return value.replace(/"/g, '%22');
  if (/^[A-Za-z0-9+/=\s]+$/.test(value)) return `data:image/png;base64,${value.replace(/\s/g, '')}`;
  return null;
}

function snapTo(value: number, step: number): number {
  return Math.round(value / step) * step;
}

/** Sigue el puntero en toda la ventana hasta que se suelta. */
function track(onMove: (e: PointerEvent) => void, onUp: () => void) {
  const move = (e: PointerEvent) => onMove(e);
  const up = () => {
    window.removeEventListener('pointermove', move);
    window.removeEventListener('pointerup', up);
    window.removeEventListener('pointercancel', up);
    onUp();
  };
  window.addEventListener('pointermove', move);
  window.addEventListener('pointerup', up);
  window.addEventListener('pointercancel', up);
}
