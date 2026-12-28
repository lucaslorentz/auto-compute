import { useEffect, useState } from "react";
import { useLocation, useNavigate, useNavigationType } from "react-router-dom";
import { readRecords, type RecordsQuery } from "./RecordsTable";

// A box on the canvas: a record, the list of one of its collections, or of a whole entity. It stays while something opened it
// A list keeps what is being looked at in it, and of which entity it is
export interface Item { id: string; openers: string[]; root: boolean; list?: Partial<RecordsQuery>; entity?: string }

export type Point = { x: number; y: number };

export type Size = { width: number; height: number };

// Groups that were opened, as "box|title"
interface Canvas { items: Item[]; positions: Record<string, Point>; toggled?: string[]; sizes?: Record<string, Size>; columns?: Record<string, string[]> }

const storageKey = "autocompute:records";

export const recordId = (ref: { entity: string; key: string }) => `${ref.entity}#${ref.key}`;

export const listId = (record: string, navigation: string) => `${record}/${navigation}`;

// The list of a whole entity, which is not opened from any record. Each one added is its own, as "all:entity:token"
export const ALL = "all:";

// Not randomUUID, which is missing when the page is served over plain HTTP from another machine
const allId = (entity: string) => `${ALL}${entity}:${crypto.getRandomValues(new Uint32Array(2)).join("")}`;

const listedEntity = (id: string) => id.slice(ALL.length, id.lastIndexOf(":"));

export function addList(canvas: Canvas, entity: string, list: Partial<RecordsQuery> = {}): Canvas {
  const id = allId(entity);
  const next = open(canvas, id, null, entity);
  return { ...next, items: next.items.map((i) => (i.id === id ? { ...i, list } : i)) };
}

export const parseRecord = (id: string) => ({ entity: id.slice(0, id.indexOf("#")), key: id.slice(id.indexOf("#") + 1) });

// A list id is "record/navigation"; entity names have no slash, keys may
export const parseList = (id: string) => {
  const slash = id.lastIndexOf("/");
  return { record: id.slice(0, slash), navigation: id.slice(slash + 1) };
};

// Columns are chosen once per relationship, for every record it is opened from
export const relationshipOf = (id: string) => {
  if (id.startsWith(ALL)) return id;
  const { record, navigation } = parseList(id);
  return `${parseRecord(record).entity}.${navigation}`;
};

function load(): Canvas {
  return JSON.parse(sessionStorage.getItem(storageKey) ?? "null") ?? { items: [], positions: {} };
}

// With an entity, the box is a list of its records
export function open(canvas: Canvas, id: string, opener: string | null, list?: string): Canvas {
  const found = canvas.items.find((i) => i.id === id);
  const item: Item = found
    ? { ...found, root: found.root || !opener, openers: opener && !found.openers.includes(opener) ? [...found.openers, opener] : found.openers }
    : { id, root: !opener, openers: opener ? [opener] : [], ...(list && { list: {}, entity: list }) };
  return { ...canvas, items: found ? canvas.items.map((i) => (i.id === id ? item : i)) : [...canvas.items, item] };
}

// What a link asks to add: a record, or the list of an entity showing what the link describes
function openAdded(canvas: Canvas, added: string, search: string): Canvas {
  if (!added.startsWith(ALL)) return open(canvas, added, null);
  const { include, ...list } = readRecords(search);
  const next = addList(canvas, added.slice(ALL.length), list);
  const { id } = next.items[next.items.length - 1];
  return { ...next, columns: { ...next.columns, [relationshipOf(id)]: include } };
}

// Drops what is no longer reachable from a record that was added by hand
function prune(canvas: Canvas, items: Item[]): Canvas {
  const kept = new Set(items.filter((i) => i.root).map((i) => i.id));
  for (let grew = true; grew;) {
    grew = false;
    for (const i of items) {
      // An opener is "box|row": entity names may have "<" and ">"
      if (!kept.has(i.id) && i.openers.some((o) => kept.has(o.split("|")[0]))) { kept.add(i.id); grew = true; }
    }
  }
  return {
    ...canvas,
    items: items.filter((i) => kept.has(i.id)).map((i) => ({ ...i, openers: i.openers.filter((o) => kept.has(o.split("|")[0])) })),
    positions: Object.fromEntries(Object.entries(canvas.positions).filter(([id]) => kept.has(id))),
  };
}

// What another record that stays also links to is not closed with the box
export const close = (canvas: Canvas, id: string, links: { source: string; target: string }[]) => {
  const rest = canvas.items.filter((i) => i.id !== id);
  const shared = new Set(links.filter((l) => l.source !== id && rest.some((i) => i.id === l.source && i.root)).map((l) => l.target));
  return prune(canvas, rest.map((i) => (shared.has(i.id) ? { ...i, root: true } : i)));
};

export const collapse = (canvas: Canvas, id: string, opener: string) =>
  prune(canvas, canvas.items.map((i) => (i.id === id ? { ...i, openers: i.openers.filter((o) => o !== opener) } : i)));

// What is on the canvas goes into the browser history: opening, closing and paging make a new entry, so back
// undoes them. Moving or resizing only updates the current one
// The open records and whole lists are also in the URL, as "r" parameters, so the screen can be sent to someone. Who opened what,
// lists of collections and positions stay in the history
const openRecords = (canvas: Canvas) => canvas.items.filter((i) => !i.list || i.id.startsWith(ALL)).map((i) => i.id);

const sameRecords = (a: string[], b: string[]) => a.length === b.length && a.every((id) => b.includes(id));

// What a link shows: the stored screen when it has those records, or else just them
function fromLink(records: string[]): Canvas {
  const stored = load();
  if (!records.length || sameRecords(openRecords(stored), records)) return stored;
  return records.reduce((canvas, id) => open(canvas, id, null, id.startsWith(ALL) ? listedEntity(id) : undefined), { items: [], positions: {} } as Canvas);
}

export function useCanvasHistory(added: string | null) {
  const location = useLocation();
  const navigate = useNavigate();
  const saved = (location.state as { canvas?: Canvas } | null)?.canvas;
  const linked = () => new URLSearchParams(location.search).getAll("r");
  const [canvas, setCanvas] = useState<Canvas>(() => {
    const start = saved ?? fromLink(linked());
    return added ? openAdded(start, added, location.search) : start;
  });

  // Back, forward, or another link pasted while here. What is written from here is not read back: it can arrive
  // after the canvas has moved on, and the two would keep overwriting each other
  const navigationType = useNavigationType();
  useEffect(() => {
    if (navigationType !== "POP") return;
    if (saved) {
      if (JSON.stringify(saved) !== JSON.stringify(canvas)) setCanvas(saved);
    } else if (linked().length && !sameRecords(openRecords(canvas), linked())) {
      setCanvas(fromLink(linked()));
    }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [location.key]);

  useEffect(() => {
    sessionStorage.setItem(storageKey, JSON.stringify(canvas));
    if (!added && JSON.stringify(saved) === JSON.stringify(canvas)) return;
    const structure = (c: Canvas) => JSON.stringify(c.items.map((i) => [i.id, i.openers, i.list, i.root]));
    // The "add" of a link is consumed in place, or going back would add the record again
    const push = !added && !!saved && structure(saved) !== structure(canvas);
    const search = new URLSearchParams(openRecords(canvas).map((id) => ["r", id])).toString();
    navigate({ pathname: location.pathname, search }, { state: { canvas }, replace: !push });
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [canvas]);

  // A link followed while already here
  const [consumed, setConsumed] = useState(added);
  useEffect(() => {
    if (added && added !== consumed) setCanvas((c) => openAdded(c, added, location.search));
    setConsumed(added);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [added]);

  return { canvas, setCanvas };
}
