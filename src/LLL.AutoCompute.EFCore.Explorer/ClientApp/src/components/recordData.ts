import type { EntDataModel, EntDetailsModel, EntityReferenceModel, EntPropertyModel } from "../models";
import { formatValue } from "./ValueRenderer";

export interface ComputedValue { member: string; consistent: boolean; stored: string | null; expected: string | null; error: string | null }

export interface Related {
  name: string; entity: string; collection: boolean; canOpen: boolean; count: number;
  reference: { key: string; label: string } | null;
}

// A record is asked with all its members, and what it calls itself
export const includeOf = (schema: EntDetailsModel) =>
  [...schema.properties, ...schema.navigations].map((m) => m.name).concat("ToString()").join(",");

// The record a reference points to, by its key and what it calls itself
const referenceText = (reference: EntityReferenceModel | null | undefined) =>
  reference ? [`#${String(reference.id)}`, reference.toStringValue].filter(Boolean).join(" ") : null;

// What a box shows of a record, from the record and the schema of its entity
export function describe(schema: EntDetailsModel, data: EntDataModel) {
  const value = (values: Record<string, unknown>, property: EntPropertyModel) => formatValue(values[property.name], property);
  const state = (member: string) => {
    const consistency = data.membersConsistency[member];
    return { member, consistent: consistency === true, error: typeof consistency === "string" ? consistency : null };
  };
  const computeds: ComputedValue[] = [
    ...schema.properties.filter((p) => p.computed)
      .map((p) => ({ ...state(p.name), stored: value(data.propertyValues, p), expected: value(data.computedValues, p) })),
    // A collection has no single value to show
    ...schema.navigations.filter((n) => n.computed).map((n) => ({
      ...state(n.name),
      stored: n.isCollection ? null : referenceText(data.referenceValues[n.name]),
      expected: n.isCollection ? null : referenceText(data.computedValues[n.name] as EntityReferenceModel | undefined),
    })),
  ];
  // A ToString that was not overridden only gives the name of the type
  const labelOf = (text: unknown, entity: string) => (text == null || text === entity ? "" : String(text));
  const navigations: Related[] = schema.navigations.map((n) => {
    const related = data.referenceValues[n.name];
    return {
      name: n.name, entity: n.targetEntity, collection: n.isCollection, canOpen: !n.isOwned, count: related?.count ?? 0,
      reference: !n.isCollection && related ? { key: String(related.id), label: labelOf(related.toStringValue, n.targetEntity) } : null,
    };
  });
  const properties = schema.properties.filter((p) => !p.computed).map((p) => ({ name: p.name, value: value(data.propertyValues, p) }));
  return { label: labelOf(data.methodValues["ToString()"], schema.name), computeds, navigations, properties };
}
