import { useState } from 'react';
import {
  bandHeight,
  bandLabel,
  ELEMENT_LABELS,
  getBand,
  IMAGE_PRESETS,
  isImage,
  mmToPx,
  pageSize,
  resizeImage,
  type BandKey,
  type Selection
} from '../model';
import type { PageDefinition, Section, TemplateDefinition, TemplateElement } from '../types';
import { CheckField, ColorField, NumberField, SelectField, TextField } from '../ui/Fields';
import { duplicateElement, removeElement, removeSection, reorderElement, updateBand, updateElement } from './ops';

interface Props {
  definition: TemplateDefinition;
  selection: Selection | null;
  onCommit: (definition: TemplateDefinition) => void;
  onSelect: (selection: Selection | null) => void;
}

export function Properties({ definition, selection, onCommit, onSelect }: Props) {
  if (!selection) {
    return <PageProperties definition={definition} onCommit={onCommit} />;
  }

  const section = getBand(definition, selection.band);
  if (!section) {
    return <p className="muted pad">La banda seleccionada ya no existe.</p>;
  }

  if (selection.element === null) {
    return (
      <BandProperties
        definition={definition}
        bandKey={selection.band}
        section={section}
        onCommit={onCommit}
        onSelect={onSelect}
      />
    );
  }

  const element = section.elements[selection.element];
  if (!element) {
    return <p className="muted pad">El elemento seleccionado ya no existe.</p>;
  }

  const band = selection.band;
  const index = selection.element;
  const set = (patch: Partial<TemplateElement>) => onCommit(updateElement(definition, band, index, patch));

  return (
    <div className="props">
      <div className="props-head">
        <h3>{ELEMENT_LABELS[element.type]}</h3>
        <span className="muted small">en {bandLabel(definition, band)}</span>
      </div>

      <TypeProperties element={element} set={set} />

      <h4>Posición y tamaño</h4>
      <div className="grid-2">
        <NumberField label="X" suffix="mm" value={element.x} min={0} onChange={(x) => set({ x })} />
        <NumberField label="Y" suffix="mm" value={element.y} min={0} onChange={(y) => set({ y })} />
        <NumberField label="Ancho" suffix="mm" value={element.width} min={0} onChange={(width) => set({ width })} />
        <NumberField label="Alto" suffix="mm" value={element.height} min={0} onChange={(height) => set({ height })} />
      </div>

      <h4>Visibilidad</h4>
      <CheckField label="Visible" checked={element.visible} onChange={(visible) => set({ visible })} />
      <TextField
        label="Mostrar solo si"
        mono
        value={element.visibleIf}
        placeholder='gt(data.descuento, 0)'
        hint="Expresión opcional; si da falso, el elemento no se dibuja."
        onChange={(v) => set({ visibleIf: v || null })}
      />
      <TextField label="Id" mono value={element.id} onChange={(v) => set({ id: v || null })} />

      <div className="button-row">
        <button type="button" onClick={() => onCommit(reorderElement(definition, band, index, true))}>
          Al frente
        </button>
        <button type="button" onClick={() => onCommit(reorderElement(definition, band, index, false))}>
          Al fondo
        </button>
        <button
          type="button"
          onClick={() => {
            const copy = duplicateElement(definition, band, index);
            if (copy) {
              onCommit(copy.definition);
              onSelect({ band, element: copy.index });
            }
          }}
        >
          Duplicar
        </button>
        <button
          type="button"
          className="danger-text"
          onClick={() => {
            onCommit(removeElement(definition, band, index));
            onSelect({ band, element: null });
          }}
        >
          Eliminar
        </button>
      </div>
    </div>
  );
}

function TypeProperties({ element, set }: { element: TemplateElement; set: (patch: Partial<TemplateElement>) => void }) {
  switch (element.type) {
    case 'text':
      return (
        <>
          <TextField
            label="Texto"
            multiline
            value={element.value}
            hint="Usa {{ }} para datos: {{data.emisor.nombre}}, {{row.cantidad}}, {{sys.pageNumber}}."
            onChange={(value) => set({ value })}
          />
          <div className="grid-2">
            <NumberField label="Tamaño" suffix="pt" value={element.fontSize} min={1} step={0.5} onChange={(fontSize) => set({ fontSize })} />
            <SelectField
              label="Fuente"
              value={element.fontFamily ?? ''}
              options={[
                { value: '', label: 'Predeterminada' },
                { value: 'Arial', label: 'Arial' },
                { value: 'Times New Roman', label: 'Times New Roman' },
                { value: 'Courier New', label: 'Courier New' }
              ]}
              onChange={(fontFamily) => set({ fontFamily: fontFamily || null })}
            />
          </div>
          <div className="check-row">
            <CheckField label="Negrita" checked={element.bold} onChange={(bold) => set({ bold })} />
            <CheckField label="Cursiva" checked={element.italic} onChange={(italic) => set({ italic })} />
            <CheckField label="Cortar en cualquier carácter" checked={element.wrapAnywhere} onChange={(wrapAnywhere) => set({ wrapAnywhere })} />
          </div>
          <div className="grid-2">
            <SelectField
              label="Alineación"
              value={element.align}
              options={[
                { value: 'left', label: 'Izquierda' },
                { value: 'center', label: 'Centro' },
                { value: 'right', label: 'Derecha' }
              ]}
              onChange={(align) => set({ align })}
            />
            <SelectField
              label="Vertical"
              value={element.verticalAlign}
              options={[
                { value: 'top', label: 'Arriba' },
                { value: 'middle', label: 'Centro' },
                { value: 'bottom', label: 'Abajo' }
              ]}
              onChange={(verticalAlign) => set({ verticalAlign })}
            />
          </div>
          <ColorField label="Color" value={element.color} onChange={(color) => set({ color: color ?? '#000000' })} />
          <ColorField label="Fondo" allowNone value={element.backgroundColor} onChange={(backgroundColor) => set({ backgroundColor })} />
        </>
      );

    case 'image':
      return (
        <>
          <TextField
            label="Origen"
            mono
            value={element.source}
            placeholder="https://… o {{data.logoUrl}}"
            hint="URL http(s), data URI o base64. Admite expresiones."
            onChange={(source) => set({ source })}
          />
          <SelectField
            label="Ajuste"
            value={element.fit}
            options={[
              { value: 'contain', label: 'Contener (sin deformar)' },
              { value: 'fill', label: 'Rellenar' },
              { value: 'width', label: 'Al ancho' },
              { value: 'height', label: 'Al alto' }
            ]}
            onChange={(fit) => set({ fit })}
          />
        </>
      );

    case 'line':
      return (
        <>
          <ColorField label="Color" value={element.color} onChange={(color) => set({ color: color ?? '#000000' })} />
          <NumberField label="Grosor" suffix="pt" value={element.thickness} min={0.1} step={0.25} onChange={(thickness) => set({ thickness })} />
          <p className="muted small">Horizontal si el ancho es mayor o igual que el alto.</p>
        </>
      );

    case 'rect':
      return (
        <>
          <ColorField label="Borde" allowNone value={element.borderColor} onChange={(borderColor) => set({ borderColor })} />
          <div className="grid-2">
            <NumberField label="Grosor del borde" suffix="pt" value={element.borderWidth} min={0} step={0.25} onChange={(borderWidth) => set({ borderWidth })} />
            <NumberField label="Esquinas" suffix="mm" value={element.cornerRadius} min={0} step={0.5} onChange={(cornerRadius) => set({ cornerRadius })} />
          </div>
          <ColorField label="Relleno" allowNone value={element.fillColor} onChange={(fillColor) => set({ fillColor })} />
        </>
      );

    case 'qr':
      return <TextField label="Contenido" mono value={element.value} onChange={(value) => set({ value })} hint="Para CFDI: {{data.qrUrl}}." />;

    case 'barcode':
      return (
        <>
          <TextField label="Contenido" mono value={element.value} onChange={(value) => set({ value })} />
          <SelectField
            label="Formato"
            value={element.format}
            options={['code128', 'code39', 'ean13', 'ean8', 'upca', 'pdf417', 'datamatrix'].map((f) => ({ value: f, label: f.toUpperCase() }))}
            onChange={(format) => set({ format })}
          />
        </>
      );
  }
}

function BandProperties(props: {
  definition: TemplateDefinition;
  bandKey: BandKey;
  section: Section;
  onCommit: (definition: TemplateDefinition) => void;
  onSelect: (selection: Selection | null) => void;
}) {
  const { definition, bandKey, section, onCommit, onSelect } = props;
  const isBody = typeof bandKey === 'number';
  const set = (patch: Partial<Section>) => onCommit(updateBand(definition, bandKey, (s) => ({ ...s, ...patch })));
  const auto = section.height === 0;

  return (
    <div className="props">
      <div className="props-head">
        <h3>{bandLabel(definition, bandKey)}</h3>
        <span className="muted small">{isBody ? 'Sección del cuerpo' : 'Se repite en cada página'}</span>
      </div>

      {isBody && <TextField label="Nombre" value={section.name} onChange={(name) => set({ name: name || null })} />}

      <CheckField
        label="Altura automática (hasta el elemento más bajo)"
        checked={auto}
        onChange={(value) => set({ height: value ? 0 : Math.round(bandHeight(section)) })}
      />
      {!auto && <NumberField label="Altura" suffix="mm" value={section.height} min={1} onChange={(height) => set({ height })} />}

      {isBody && (
        <>
          <TextField
            label="Repetir por cada elemento de"
            mono
            value={section.dataSource}
            placeholder="data.conceptos"
            hint="Arreglo de los datos. Dentro de la sección usa {{row.campo}} y {{rowNumber}}."
            onChange={(dataSource) => set({ dataSource: dataSource || null })}
          />
          <TextField
            label="Mostrar solo si"
            mono
            value={section.visibleIf}
            placeholder="gt(row.cantidad, 0)"
            onChange={(visibleIf) => set({ visibleIf: visibleIf || null })}
          />
        </>
      )}

      <h4>Elementos ({section.elements.length})</h4>
      {section.elements.length === 0 ? (
        <p className="muted small">Arrastra componentes desde la izquierda.</p>
      ) : (
        <ul className="element-list">
          {section.elements.map((e, i) => (
            <li key={i}>
              <button type="button" className="link" onClick={() => onSelect({ band: bandKey, element: i })}>
                <span className="muted small">{ELEMENT_LABELS[e.type]}</span>{' '}
                {'value' in e ? e.value : 'source' in e ? e.source : e.id}
              </button>
            </li>
          ))}
        </ul>
      )}

      {(!isBody || definition.sections.length > 1) && (
        <div className="button-row">
          <button
            type="button"
            className="danger-text"
            onClick={() => {
              if (section.elements.length === 0 || confirm(`¿Eliminar "${bandLabel(definition, bandKey)}" y sus ${section.elements.length} elemento(s)?`)) {
                onCommit(removeSection(definition, bandKey));
                onSelect(null);
              }
            }}
          >
            Eliminar {isBody ? 'sección' : bandKey === 'header' ? 'encabezado' : 'pie'}
          </button>
        </div>
      )}
    </div>
  );
}

function PageProperties({
  definition,
  onCommit
}: {
  definition: TemplateDefinition;
  onCommit: (definition: TemplateDefinition) => void;
}) {
  const page = definition.page;
  const onChange = (next: PageDefinition) => onCommit({ ...definition, page: next });
  const size = (page.size ?? '').toLowerCase();
  const preset = ['letter', 'legal', 'a4', 'a5'].includes(size) ? size : 'custom';
  const resolved = pageSize(page);
  const image = isImage(definition);
  const px = { width: mmToPx(resolved.width), height: mmToPx(resolved.height) };

  const setKind = (kind: string) => {
    if (kind === 'image') {
      // Una imagen se mide en píxeles enteros: se fija el tamaño actual redondeado.
      onCommit({ ...resizeImage({ ...definition, kind: 'image' }, px.width, px.height) });
    } else {
      onCommit({ ...definition, kind: 'document' });
    }
  };

  return (
    <div className="props">
      <div className="props-head">
        <h3>{image ? 'Imagen' : 'Página'}</h3>
        <span className="muted small">
          {image ? `${px.width} × ${px.height} px` : `${resolved.width.toFixed(1)} × ${resolved.height.toFixed(1)} mm`}
        </span>
      </div>
      <SelectField
        label="Salida"
        value={image ? 'image' : 'document'}
        options={[
          { value: 'document', label: 'Documento (PDF)' },
          { value: 'image', label: 'Imagen (PNG)' }
        ]}
        onChange={setKind}
      />
      {image ? (
        <>
          <SelectField
            label="Tamaño"
            value={IMAGE_PRESETS.findIndex((p) => p.width === px.width && p.height === px.height).toString()}
            options={[
              ...IMAGE_PRESETS.map((p, i) => ({ value: String(i), label: `${p.label} — ${p.width} × ${p.height}` })),
              { value: '-1', label: 'Personalizado' }
            ]}
            onChange={(value) => {
              const chosen = IMAGE_PRESETS[Number(value)];
              if (chosen) onCommit(resizeImage(definition, chosen.width, chosen.height));
            }}
          />
          <div className="grid-2">
            <NumberField label="Ancho" suffix="px" value={px.width} min={16} step={1} onChange={(width) => onCommit(resizeImage(definition, Math.round(width), px.height))} />
            <NumberField label="Alto" suffix="px" value={px.height} min={16} step={1} onChange={(height) => onCommit(resizeImage(definition, px.width, Math.round(height)))} />
          </div>
          <p className="muted small">
            Las posiciones y tamaños de los elementos siguen en mm (1 px = 0.2646 mm). La API la entrega en PNG; con <code>dpi: 192</code> sale
            al doble de resolución.
          </p>
        </>
      ) : (
        <SelectField
          label="Tamaño"
          value={preset}
          options={[
            { value: 'letter', label: 'Carta' },
            { value: 'legal', label: 'Oficio' },
            { value: 'a4', label: 'A4' },
            { value: 'a5', label: 'A5' },
            { value: 'custom', label: 'Personalizado' }
          ]}
          onChange={(value) =>
            onChange(value === 'custom' ? { ...page, size: null, width: resolved.width, height: resolved.height } : { ...page, size: value })
          }
        />
      )}
      {image ? null : preset === 'custom' ? (
        <div className="grid-2">
          <NumberField label="Ancho" suffix="mm" value={page.width} min={20} onChange={(width) => onChange({ ...page, width })} />
          <NumberField label="Alto" suffix="mm" value={page.height} min={20} onChange={(height) => onChange({ ...page, height })} />
        </div>
      ) : (
        <SelectField
          label="Orientación"
          value={page.orientation === 'landscape' ? 'landscape' : 'portrait'}
          options={[
            { value: 'portrait', label: 'Vertical' },
            { value: 'landscape', label: 'Horizontal' }
          ]}
          onChange={(orientation) => onChange({ ...page, orientation })}
        />
      )}
      <h4>Márgenes</h4>
      <div className="grid-2">
        <NumberField label="Arriba" suffix="mm" value={page.margin.top} min={0} onChange={(top) => onChange({ ...page, margin: { ...page.margin, top } })} />
        <NumberField label="Abajo" suffix="mm" value={page.margin.bottom} min={0} onChange={(bottom) => onChange({ ...page, margin: { ...page.margin, bottom } })} />
        <NumberField label="Izquierda" suffix="mm" value={page.margin.left} min={0} onChange={(left) => onChange({ ...page, margin: { ...page.margin, left } })} />
        <NumberField label="Derecha" suffix="mm" value={page.margin.right} min={0} onChange={(right) => onChange({ ...page, margin: { ...page.margin, right } })} />
      </div>
      <h4>Fondo</h4>
      <p className="muted small">
        Para llenar un formato oficial: el fondo cubre la página completa y los elementos se colocan encima.
      </p>
      <BackgroundField
        label="Imagen (PNG o JPG)"
        accept="image/png,image/jpeg"
        value={page.background}
        hint="Se ve en el lienzo, en la vista previa y en el PDF."
        onChange={(background) => onChange({ ...page, background })}
      />
      <BackgroundField
        label="PDF"
        accept="application/pdf"
        value={page.backgroundPdf}
        hint="Cada página del documento usa la página correspondiente del PDF; si hay más, se repite la última. Solo se ve en el PDF generado."
        onChange={(backgroundPdf) => onChange({ ...page, backgroundPdf })}
      />
      <p className="muted small">Selecciona un elemento o una banda en el lienzo para editarlo.</p>
    </div>
  );
}

const MAX_BACKGROUND_BYTES = 5 * 1024 * 1024;

/** Origen del fondo: archivo subido (se guarda como data URI), URL o expresión. */
function BackgroundField(props: {
  label: string;
  accept: string;
  value: string | null | undefined;
  hint: string;
  onChange: (value: string | null) => void;
}) {
  const { label, accept, value, hint, onChange } = props;
  const [error, setError] = useState<string | null>(null);
  const inline = value?.startsWith('data:');

  const upload = (file: File | undefined) => {
    setError(null);
    if (!file) return;
    if (!accept.split(',').includes(file.type)) {
      setError('Tipo de archivo no admitido.');
      return;
    }
    if (file.size > MAX_BACKGROUND_BYTES) {
      setError('El archivo pasa de 5 MB.');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => onChange(String(reader.result));
    reader.onerror = () => setError('No se pudo leer el archivo.');
    reader.readAsDataURL(file);
  };

  return (
    <div className="field">
      <span className="field-label">{label}</span>
      {inline ? (
        <span className="muted small">Archivo incluido en la plantilla ({Math.round((value!.length * 3) / 4 / 1024)} KB)</span>
      ) : (
        <input type="text" className="mono" value={value ?? ''} placeholder="https://… o {{data.fondo}}" onChange={(e) => onChange(e.target.value || null)} />
      )}
      <span className="file-row">
        <label className="button-like">
          <input type="file" accept={accept} onChange={(e) => upload(e.target.files?.[0])} />
          <span>Subir archivo</span>
        </label>
        {value && (
          <button type="button" className="danger-text" onClick={() => onChange(null)}>
            Quitar
          </button>
        )}
      </span>
      {error ? <span className="field-error">{error}</span> : <span className="field-hint">{hint}</span>}
    </div>
  );
}
