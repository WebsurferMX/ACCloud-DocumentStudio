import { useCallback, useRef, useState } from 'react';

const LIMIT = 100;

interface HistoryState<T> {
  past: T[];
  present: T;
  future: T[];
}

/**
 * Estado con deshacer/rehacer. Un arrastre llama begin() al empezar, update()
 * en cada movimiento (sin crear pasos) y end() al soltar: queda un solo paso.
 */
export function useHistory<T>(initial: T) {
  const [state, setState] = useState<HistoryState<T>>({ past: [], present: initial, future: [] });
  const pending = useRef<T | null>(null);

  /** Cambio normal: crea un paso de historial. */
  const commit = useCallback((next: T | ((current: T) => T)) => {
    setState((s) => {
      const value = typeof next === 'function' ? (next as (c: T) => T)(s.present) : next;
      if (value === s.present) return s;
      return { past: [...s.past, s.present].slice(-LIMIT), present: value, future: [] };
    });
  }, []);

  const begin = useCallback(() => {
    setState((s) => {
      pending.current = s.present;
      return s;
    });
  }, []);

  /** Cambio intermedio (durante un arrastre): no crea paso. */
  const update = useCallback((next: T | ((current: T) => T)) => {
    setState((s) => ({ ...s, present: typeof next === 'function' ? (next as (c: T) => T)(s.present) : next }));
  }, []);

  const end = useCallback(() => {
    setState((s) => {
      const before = pending.current;
      pending.current = null;
      if (before === null || before === s.present) return s;
      return { past: [...s.past, before].slice(-LIMIT), present: s.present, future: [] };
    });
  }, []);

  const undo = useCallback(() => {
    setState((s) => (s.past.length === 0 ? s : { past: s.past.slice(0, -1), present: s.past[s.past.length - 1], future: [s.present, ...s.future] }));
  }, []);

  const redo = useCallback(() => {
    setState((s) => (s.future.length === 0 ? s : { past: [...s.past, s.present], present: s.future[0], future: s.future.slice(1) }));
  }, []);

  /** Reemplaza todo (al cargar una versión) y vacía el historial. */
  const reset = useCallback((value: T) => setState({ past: [], present: value, future: [] }), []);

  return {
    value: state.present,
    canUndo: state.past.length > 0,
    canRedo: state.future.length > 0,
    commit,
    begin,
    update,
    end,
    undo,
    redo,
    reset
  };
}
