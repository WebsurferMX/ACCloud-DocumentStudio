import type { BandKey } from '../model';
import { emptySection } from '../model';
import type { Section, TemplateDefinition, TemplateElement } from '../types';

// Cambios inmutables sobre la definición: cada función devuelve un objeto nuevo
// y comparte lo que no cambió (así el historial guarda copias baratas).

export function updateBand(definition: TemplateDefinition, key: BandKey, change: (section: Section) => Section): TemplateDefinition {
  if (key === 'header') {
    return definition.header ? { ...definition, header: change(definition.header) } : definition;
  }
  if (key === 'footer') {
    return definition.footer ? { ...definition, footer: change(definition.footer) } : definition;
  }
  const sections = definition.sections.slice();
  sections[key] = change(sections[key]);
  return { ...definition, sections };
}

export function updateElement(
  definition: TemplateDefinition,
  key: BandKey,
  index: number,
  patch: Partial<TemplateElement>
): TemplateDefinition {
  return updateBand(definition, key, (section) => {
    const elements = section.elements.slice();
    elements[index] = { ...elements[index], ...patch } as TemplateElement;
    return { ...section, elements };
  });
}

export function addElement(definition: TemplateDefinition, key: BandKey, element: TemplateElement): { definition: TemplateDefinition; index: number } {
  let index = 0;
  const next = updateBand(definition, key, (section) => {
    index = section.elements.length;
    const zIndex = Math.max(0, ...section.elements.map((e) => e.zIndex)) + (section.elements.length ? 1 : 0);
    return { ...section, elements: [...section.elements, { ...element, zIndex }] };
  });
  return { definition: next, index };
}

export function removeElement(definition: TemplateDefinition, key: BandKey, index: number): TemplateDefinition {
  return updateBand(definition, key, (section) => ({ ...section, elements: section.elements.filter((_, i) => i !== index) }));
}

export function duplicateElement(definition: TemplateDefinition, key: BandKey, index: number): { definition: TemplateDefinition; index: number } | null {
  const section = key === 'header' ? definition.header : key === 'footer' ? definition.footer : definition.sections[key];
  const original = section?.elements[index];
  if (!original) return null;

  const copy = { ...original, id: original.id ? `${original.id}_copia` : null, x: original.x + 3, y: original.y + 3 };
  return addElement(definition, key, copy);
}

/** Mueve el elemento al frente o al fondo (zIndex). */
export function reorderElement(definition: TemplateDefinition, key: BandKey, index: number, toFront: boolean): TemplateDefinition {
  return updateBand(definition, key, (section) => {
    const values = section.elements.map((e) => e.zIndex);
    const zIndex = toFront ? Math.max(...values) + 1 : Math.min(...values) - 1;
    const elements = section.elements.slice();
    elements[index] = { ...elements[index], zIndex };
    return { ...section, elements };
  });
}

export function addSection(definition: TemplateDefinition): { definition: TemplateDefinition; key: number } {
  const sections = [...definition.sections, emptySection(`Sección ${definition.sections.length + 1}`)];
  return { definition: { ...definition, sections }, key: sections.length - 1 };
}

export function removeSection(definition: TemplateDefinition, key: BandKey): TemplateDefinition {
  if (key === 'header') return { ...definition, header: null };
  if (key === 'footer') return { ...definition, footer: null };
  return { ...definition, sections: definition.sections.filter((_, i) => i !== key) };
}

export function moveSection(definition: TemplateDefinition, index: number, delta: -1 | 1): { definition: TemplateDefinition; key: number } {
  const target = index + delta;
  if (target < 0 || target >= definition.sections.length) return { definition, key: index };

  const sections = definition.sections.slice();
  [sections[index], sections[target]] = [sections[target], sections[index]];
  return { definition: { ...definition, sections }, key: target };
}
