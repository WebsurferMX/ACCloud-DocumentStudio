import { useEffect, useState } from 'react';
import { api, ApiError } from '../api';
import { emptyDefinition } from '../model';
import type { TemplateSummary } from '../types';
import { ErrorBanner, Field, Modal } from '../ui/Fields';

export function errorText(e: unknown): string {
  return e instanceof ApiError ? e.message : 'Ocurrió un error inesperado.';
}

/** Nombres de la galería de plantillas incluidas. */
export const BUILT_IN: Record<string, { label: string; description: string }> = {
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

export function NewTemplateModal({
  onClose,
  onCreated,
  initialStart = 'blank',
  hint
}: {
  onClose: () => void;
  onCreated: (id: string) => void;
  /** 'blank', el nombre de una plantilla incluida o 'gallery' (la primera de la galería). */
  initialStart?: string;
  hint?: string;
}) {
  const [name, setName] = useState('');
  const [start, setStart] = useState(initialStart === 'gallery' ? '' : initialStart);
  const [builtIn, setBuiltIn] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api
      .builtIn()
      .then((list) => {
        setBuiltIn(list);
        if (initialStart === 'gallery') setStart(list[0] ?? 'blank');
      })
      .catch(() => {
        setBuiltIn([]);
        if (initialStart === 'gallery') setStart('blank');
      });
  }, [initialStart]);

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
          <button type="button" className="primary" onClick={create} disabled={busy || !name.trim() || !start}>
            {busy ? 'Creando…' : 'Crear y abrir'}
          </button>
        </>
      }
    >
      {hint && <p className="banner info">{hint}</p>}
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

async function copyText(value: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(value);
    return true;
  } catch {
    // Sin permiso de portapapeles: el texto se puede seleccionar a mano.
    return false;
  }
}

export function CopyBox({ value }: { value: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    if (await copyText(value)) {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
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

/** Bloque de código de varias líneas con botón para copiar. */
export function CodeBlock({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    if (await copyText(value)) {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    }
  };

  return (
    <div className="code-block">
      <div className="code-block-head">
        <span className="muted small">{label}</span>
        <button type="button" onClick={copy}>
          {copied ? 'Copiado' : 'Copiar'}
        </button>
      </div>
      <pre className="mono">{value}</pre>
    </div>
  );
}
