import { useEffect, useState, type ReactNode } from 'react';

interface FieldProps {
  label: string;
  hint?: string;
  children: ReactNode;
}

export function Field({ label, hint, children }: FieldProps) {
  return (
    <label className="field">
      <span className="field-label">{label}</span>
      {children}
      {hint && <span className="field-hint">{hint}</span>}
    </label>
  );
}

/**
 * Número que se confirma al salir del campo o con Enter, para que escribir
 * "1." o borrar el valor no altere la plantilla a medias.
 */
export function NumberField(props: {
  label: string;
  value: number;
  onChange: (value: number) => void;
  step?: number;
  min?: number;
  max?: number;
  suffix?: string;
  hint?: string;
}) {
  const { label, value, onChange, step = 0.5, min, max, suffix, hint } = props;
  const [text, setText] = useState(format(value));

  useEffect(() => setText(format(value)), [value]);

  const commit = () => {
    const parsed = Number(text.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      const clamped = Math.min(max ?? Infinity, Math.max(min ?? -Infinity, parsed));
      if (clamped !== value) onChange(clamped);
      setText(format(clamped));
    } else {
      setText(format(value));
    }
  };

  return (
    <Field label={label} hint={hint}>
      <span className="input-suffix">
        <input
          type="number"
          step={step}
          min={min}
          max={max}
          value={text}
          onChange={(e) => setText(e.target.value)}
          onBlur={commit}
          onKeyDown={(e) => e.key === 'Enter' && commit()}
        />
        {suffix && <span>{suffix}</span>}
      </span>
    </Field>
  );
}

function format(value: number): string {
  return String(Math.round(value * 100) / 100);
}

export function TextField(props: {
  label: string;
  value: string | null | undefined;
  onChange: (value: string) => void;
  placeholder?: string;
  hint?: string;
  multiline?: boolean;
  mono?: boolean;
}) {
  const { label, value, onChange, placeholder, hint, multiline, mono } = props;
  const className = mono ? 'mono' : undefined;

  return (
    <Field label={label} hint={hint}>
      {multiline ? (
        <textarea className={className} rows={3} value={value ?? ''} placeholder={placeholder} onChange={(e) => onChange(e.target.value)} />
      ) : (
        <input className={className} type="text" value={value ?? ''} placeholder={placeholder} onChange={(e) => onChange(e.target.value)} />
      )}
    </Field>
  );
}

export function ColorField(props: {
  label: string;
  value: string | null | undefined;
  onChange: (value: string | null) => void;
  allowNone?: boolean;
}) {
  const { label, value, onChange, allowNone } = props;

  return (
    <Field label={label}>
      <span className="color-field">
        <input type="color" value={value || '#ffffff'} onChange={(e) => onChange(e.target.value)} disabled={allowNone && !value} />
        <input type="text" className="mono" value={value ?? ''} placeholder={allowNone ? 'ninguno' : '#000000'} onChange={(e) => onChange(e.target.value || (allowNone ? null : '#000000'))} />
        {allowNone && (
          <button type="button" className="link" onClick={() => onChange(value ? null : '#ffffff')}>
            {value ? 'Quitar' : 'Agregar'}
          </button>
        )}
      </span>
    </Field>
  );
}

export function SelectField<T extends string>(props: {
  label: string;
  value: T;
  options: { value: T; label: string }[];
  onChange: (value: T) => void;
}) {
  return (
    <Field label={props.label}>
      <select value={props.value} onChange={(e) => props.onChange(e.target.value as T)}>
        {props.options.map((o) => (
          <option key={o.value} value={o.value}>
            {o.label}
          </option>
        ))}
      </select>
    </Field>
  );
}

export function CheckField(props: { label: string; checked: boolean; onChange: (value: boolean) => void }) {
  return (
    <label className="check">
      <input type="checkbox" checked={props.checked} onChange={(e) => props.onChange(e.target.checked)} />
      <span>{props.label}</span>
    </label>
  );
}

export function Modal(props: { title: string; onClose: () => void; children: ReactNode; footer?: ReactNode; wide?: boolean }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && props.onClose();
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [props]);

  return (
    <div className="modal-backdrop" onMouseDown={(e) => e.target === e.currentTarget && props.onClose()}>
      <div className={`modal${props.wide ? ' wide' : ''}`} role="dialog" aria-modal="true" aria-label={props.title}>
        <header>
          <h2>{props.title}</h2>
          <button type="button" className="icon" onClick={props.onClose} aria-label="Cerrar">
            ×
          </button>
        </header>
        <div className="modal-body">{props.children}</div>
        {props.footer && <footer>{props.footer}</footer>}
      </div>
    </div>
  );
}

export function ErrorBanner({ message, onClose }: { message: string | null; onClose?: () => void }) {
  if (!message) return null;
  return (
    <div className="banner error" role="alert">
      <span>{message}</span>
      {onClose && (
        <button type="button" className="icon" onClick={onClose} aria-label="Cerrar">
          ×
        </button>
      )}
    </div>
  );
}

export function formatDate(value?: string | null): string {
  if (!value) return '—';
  return new Date(value).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' });
}
