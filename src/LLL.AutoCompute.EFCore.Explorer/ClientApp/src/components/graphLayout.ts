import dagre from "dagre";
import type { EntComputedModel } from "../models";
import { resultKey } from "../results";
import { type State } from "./checks";

export interface NodeData extends Record<string, unknown> {
  entity: string; member: string; state: State; detail: string; origin: boolean; faded: boolean; chosen: boolean;
  rows?: Row[];
}

export type Section = "Computeds" | "Properties" | "Navigations";

interface Row { key: string; member: string; section: Section; computed: boolean; state: State; detail: string; faded: boolean; chosen: boolean }

export type Edge_ = { source: string; target: string };

export const WIDTH = 240;

export const HEIGHT = 52;

export const READ_HEIGHT = 36;

export const COLUMNS = 5;

export const HEADER_HEIGHT = 30;

export const ROW_HEIGHT = 24;

export const SECTION_HEIGHT = 18;

// A box is only split in titled sections when it has more than computeds
export function sectionTitles(rows: { section: Section }[]) {
  const titled = rows.some((r) => r.section !== "Computeds");
  return rows.map((r, i) => (titled && r.section !== rows[i - 1]?.section ? r.section : null));
}

export const boxHeight = (rows: { section: Section }[]) =>
  HEADER_HEIGHT + rows.length * ROW_HEIGHT + sectionTitles(rows).filter(Boolean).length * SECTION_HEIGHT;

// Lanes for the arrows inside each box: arrows from one row share a lane, and overlapping ones never do
export function loopLanes(rows: Map<string, { key: string }[]>, owner: Map<string, string>, edges: Edge_[]) {
  const lanes = new Map<string, number>();
  for (const [entity, list] of rows) {
    const index = new Map(list.map((r, i) => [r.key, i]));
    const spans = new Map<string, [number, number]>();
    for (const e of edges) {
      if (owner.get(e.source) !== entity || owner.get(e.target) !== entity) continue;
      const [from, to] = spans.get(e.source) ?? [index.get(e.source)!, index.get(e.source)!];
      spans.set(e.source, [Math.min(from, index.get(e.target)!), Math.max(to, index.get(e.target)!)]);
    }
    const taken: [number, number][][] = [];
    for (const [source, [from, to]] of [...spans].sort((a, b) => a[1][1] - a[1][0] - (b[1][1] - b[1][0]))) {
      let lane = taken.findIndex((used) => used.every(([a, b]) => to < a || from > b));
      if (lane < 0) lane = taken.push([]) - 1;
      taken[lane].push([from, to]);
      lanes.set(source, lane);
    }
  }
  return lanes;
}

// How far the focus brings along one side: nothing, a single step, or the whole chain
export type Level = "none" | "1" | "all";

type Levels = { dependencies: Level; dependents: Level };

// The nodes and, as far as asked on each side, what they depend on and what depends on them.
// A single step is taken on what is written in the computeds, which includes what the drawing only shows through another arrow
export function related(ids: string[], edges: Edge_[], levels: Levels = { dependencies: "all", dependents: "all" }, written = edges) {
  const found = new Set(ids);
  // Edges go from what is read to what uses it
  const walks = [["source", "target", "dependents"], ["target", "source", "dependencies"]] as const;
  for (const [from, to, side] of walks.filter(([, , side]) => levels[side] !== "none")) {
    const single = levels[side] === "1";
    const queue = [...ids];
    const seen = new Set(ids);
    while (queue.length) {
      const current = queue.pop()!;
      for (const e of single ? written : edges) {
        if (e[from] === current && !seen.has(e[to])) { seen.add(e[to]); found.add(e[to]); if (!single) queue.push(e[to]); }
      }
    }
  }
  return found;
}

// The lines of a narrowed focus: a side one level deep has only those that touch the focus itself,
// a side followed all the way has the whole chain, and nothing else is drawn
export function focusEdges(roots: string[], edges: Edge_[], written: Edge_[], levels: Levels) {
  const along = (side: keyof Levels, end: "source" | "target") => {
    if (levels[side] === "none") return [];
    if (levels[side] === "1") return written.filter((e) => roots.includes(e[end]));
    const chain = related(roots, edges, { dependencies: "none", dependents: "none", [side]: "all" });
    return edges.filter((e) => chain.has(e.source) && chain.has(e.target));
  };
  const between = edges.filter((e) => roots.includes(e.source) && roots.includes(e.target));
  const lines = [...between, ...along("dependencies", "target"), ...along("dependents", "source")];
  return [...new Map(lines.filter((e) => e.source !== e.target).map((e) => [`${e.source}>${e.target}`, e])).values()];
}

// An entity stands for all of its computeds
export function rootsOf(ids: string[], computeds: EntComputedModel[]) {
  return ids.flatMap((id) => {
    const own = computeds.filter((c) => c.entity === id).map((c) => resultKey(c.entity, c.member));
    return own.length ? own : [id];
  });
}

// Edges between computeds, without the ones already implied by a longer path
export function buildEdges(computeds: EntComputedModel[]) {
  const keys = new Set(computeds.map((c) => resultKey(c.entity, c.member)));
  const parents = new Map<string, Set<string>>();
  for (const c of computeds) {
    const id = resultKey(c.entity, c.member);
    const deps = [...(c.allEntitiesDependencies ?? []), ...(c.loadedEntitiesDependencies ?? []), ...(c.dependencies ?? [])]
      .map((d) => resultKey(d.entityName, d.memberName));
    parents.set(id, new Set(deps.filter((d) => keys.has(d) && d !== id)));
  }

  const ancestors = (id: string, seen = new Set<string>()) => {
    for (const p of parents.get(id) ?? []) {
      if (!seen.has(p)) { seen.add(p); ancestors(p, seen); }
    }
    return seen;
  };

  const edges: Edge_[] = [];
  for (const [target, sources] of parents) {
    for (const source of sources) {
      const implied = [...sources].some((other) => other !== source && ancestors(other).has(source) && !ancestors(source).has(other));
      if (!implied) edges.push({ source, target });
    }
  }
  return { edges, ancestors };
}

// Each group of linked nodes is laid out on its own, and the groups are packed in columns next to the largest
export function pack(ids: Set<string>, edges: Edge_[], sizeOf: (id: string) => { width: number; height: number }) {
  const pending = new Set(ids);
  const groups: { nodes: Map<string, { x: number; y: number }>; width: number; height: number }[] = [];
  while (pending.size) {
    const members = new Set<string>([pending.values().next().value!]);
    for (const id of members) {
      for (const e of edges) {
        if (e.source === id) members.add(e.target);
        if (e.target === id) members.add(e.source);
      }
    }
    members.forEach((id) => pending.delete(id));

    const graph = new dagre.graphlib.Graph();
    graph.setGraph({ rankdir: "LR", nodesep: 8, ranksep: 70 });
    graph.setDefaultEdgeLabel(() => ({}));
    members.forEach((id) => graph.setNode(id, sizeOf(id)));
    edges.filter((e) => members.has(e.source)).forEach((e) => graph.setEdge(e.source, e.target));
    dagre.layout(graph);

    const boxes = [...members].map((id) => {
      const node = graph.node(id);
      return { id, x: node.x - node.width / 2, y: node.y - node.height / 2, ...sizeOf(id) };
    });
    const left = Math.min(...boxes.map((n) => n.x));
    const top = Math.min(...boxes.map((n) => n.y));
    groups.push({
      nodes: new Map(boxes.map((n) => [n.id, { x: n.x - left, y: n.y - top }])),
      width: Math.max(...boxes.map((n) => n.x + n.width)) - left,
      height: Math.max(...boxes.map((n) => n.y + n.height)) - top,
    });
  }
  groups.sort((a, b) => b.height - a.height);

  const positions = new Map<string, { x: number; y: number }>();
  const area = groups.reduce((sum, g) => sum + (g.width + 90) * (g.height + 36), 0);
  const limit = Math.max(groups[0]?.height ?? 0, Math.sqrt(area / 1.9));
  let x = 0, y = 0, column = 0, bottom = 0;
  for (const group of groups) {
    if (y > 0 && y + group.height > limit) { x += column + 90; y = 0; column = 0; }
    group.nodes.forEach((p, id) => positions.set(id, { x: x + p.x, y: y + p.y }));
    bottom = Math.max(bottom, y + group.height);
    y += group.height + 36;
    column = Math.max(column, group.width);
  }
  return { positions, bottom };
}
