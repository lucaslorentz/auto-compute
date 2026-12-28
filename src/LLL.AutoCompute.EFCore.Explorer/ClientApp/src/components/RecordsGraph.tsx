import RefreshIcon from "@mui/icons-material/Refresh";
import DeleteSweepIcon from "@mui/icons-material/DeleteSweep";
import { IconAction } from "./IconAction";
import { Background, Controls, MarkerType, Panel, ReactFlow, applyNodeChanges, type Edge, type Node, type ReactFlowInstance, type Viewport } from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { Box, Button, LinearProgress, Stack, Typography } from "@mui/material";
import CloseIcon from "@mui/icons-material/Close";
import { useEffect, useRef, useState } from "react";
import { useQueries, useQuery, useQueryClient } from "react-query";
import { useSearchParams } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel, EntDataModel, EntDetailsModel, EntModel } from "../models";
import { describe, includeOf } from "./recordData";
import { BAR_HEIGHT } from "./AppShell";
import { usePeriod } from "./Period";
import { shortName } from "./checks";
import { ExpressionView } from "./ExpressionView";
import { RightPanel } from "./RightPanel";
import { ANY, DEFAULT_COLUMNS, DEFAULT_QUERY, recordsPath, reviveDates, type GraphActions, type RecordsQuery } from "./RecordsTable";
import { ALL, type Item, type Point, type Size, addList, close, collapse, listId, open, parseList, parseRecord, recordId, relationshipOf, useCanvasHistory } from "./recordsCanvas";
import { AddMenu, TOOL } from "./AddRecordMenu";
import { type BoxData, type Row, heightOf, nodeTypes, widthOf } from "./RecordsBox";

// Where the canvas was looked at from, so a reload or another tab does not leave the boxes out of sight
const viewportKey = "autocompute:records:viewport";

// New boxes go to the right of what opened them, below whatever is already there
function place(positions: Record<string, Point>, heights: Map<string, number>, widths: Map<string, number>, id: string, item: Item): Point {
  const opener = item.openers[0]?.split("|")[0];
  const from = opener ? positions[opener] : undefined;
  const x = from ? from.x + widths.get(opener!)! + 90 : 0;
  let y = from ? from.y : 0;
  const placed = Object.entries(positions).filter(([other]) => other !== id && heights.has(other));
  for (;;) {
    const hit = placed.find(([other, p]) => x < p.x + widths.get(other)! + 20 && p.x < x + widths.get(id)! + 20 && y < p.y + heights.get(other)! + 24 && p.y < y + heights.get(id)! + 24);
    if (!hit) return { x, y };
    y = hit[1].y + heights.get(hit[0])! + 24;
  }
}

export function RecordsGraph() {
  const [search] = useSearchParams();
  const ents = useQuery(["ents"], () => apiFetch<EntModel[]>(`/ents`)).data ?? [];
  const computeds = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];
  const added = search.get("add");
  const [period] = usePeriod();
  const { canvas, setCanvas } = useCanvasHistory(added);
  const [picked, setPicked] = useState<{ box: string; member: string } | null>(null);
  const [nodes, setNodes] = useState<Node<BoxData>[]>([]);
  const [flow, setFlow] = useState<ReactFlowInstance<Node<BoxData>, Edge> | null>(null);
  const [viewport] = useState<Viewport | null>(() => JSON.parse(sessionStorage.getItem(viewportKey) ?? "null"));
  // Without a remembered view, frame what is there once it is drawn
  const framed = useRef(!!viewport);
  useEffect(() => {
    if (framed.current || !flow || !nodes.length) return;
    framed.current = true;
    setTimeout(() => void flow.fitView({ padding: 0.05, maxZoom: 1 }), 100);
  }, [flow, nodes]);

  // Lists read their own records; here only the single ones
  const records = canvas.items.filter((i) => !i.list);
  const options = { retry: false, keepPreviousData: true, staleTime: 60_000 };
  const names = [...new Set(records.map((item) => parseRecord(item.id).entity))];
  const schemas = useQueries(names.map((name) => ({ ...options, queryKey: ["ents", name], queryFn: () => apiFetch<EntDetailsModel>(`/ents/${name}`) })));
  const schemaOf = (id: string) => schemas[names.indexOf(parseRecord(id).entity)];
  const queries = useQueries(records.map((item) => {
    const { entity, key } = parseRecord(item.id);
    const schema = schemaOf(item.id).data;
    return {
      ...options, enabled: !!schema, queryKey: ["ents", entity, "items", key, "explorer"],
      queryFn: () => apiFetch<EntDataModel>(`/ents/${entity}/items/${encodeURIComponent(key)}?include=${encodeURIComponent(includeOf(schema!))}`),
    };
  }));
  const queryClient = useQueryClient();
  const loaded = new Map(records.map((item, i) => {
    const schema = schemaOf(item.id);
    const data = queries[i].data && schema.data ? describe(schema.data, queries[i].data) : undefined;
    const error = queries[i].error ?? schema.error;
    return [item.id, { data, error, isLoading: !data && !error }];
  }));
  const version = [...queries, ...schemas].map((q) => `${q.status}${q.dataUpdatedAt}`).join();
  const has = (id: string) => canvas.items.some((i) => i.id === id);
  const openedBy = (id: string, opener: string) => !!canvas.items.find((i) => i.id === id)?.openers.includes(opener);

  const boxOf = (item: Item): BoxData => {
    const query = loaded.get(item.id);
    const failed = query?.error ? [{ kind: "text" as const, text: (query.error as Error).message, error: true }] : null;
    const box = {
      picked: picked?.box === item.id ? picked.member : null,
      size: canvas.sizes?.[item.id],
      onResize: ({ x, y, width, height }: Size & Point) => setCanvas((c) => ({
        ...c, sizes: { ...c.sizes, [item.id]: { width, height } }, positions: { ...c.positions, [item.id]: { x, y } },
      })),
    };

    if (item.list) {
      const all = item.id.startsWith(ALL);
      const { record, navigation } = all ? { record: "", navigation: "" } : parseList(item.id);
      const parent = parseRecord(record);
      const relationship = relationshipOf(item.id);
      const stored = { ...DEFAULT_QUERY, include: canvas.columns?.[relationship] ?? DEFAULT_COLUMNS, ...item.list };
      const query = { ...stored, filters: reviveDates(stored.filters), since: stored.since && new Date(stored.since) };
      const onChange = ({ include, ...patch }: Partial<RecordsQuery>) => setCanvas((c) => ({
        ...c,
        ...(include && { columns: { ...c.columns, [relationship]: include } }),
        items: c.items.map((i) => (i.id === item.id ? { ...i, list: { ...i.list, ...patch } } : i)),
      }));
      const opener = (row: string) => `${item.id}|${row}`;
      const toggle = (row: string, id: string, list?: string) => setCanvas((c) =>
        (c.items.find((i) => i.id === id)?.openers.includes(opener(row)) ? collapse(c, id, opener(row)) : open(c, id, opener(row), list)));
      const linked = [...new Set(canvas.items.flatMap((i) => i.openers)
        .flatMap((o) => (o.startsWith(`${item.id}|`) ? [o.slice(item.id.length + 1)] : [])))];
      const graph: GraphActions = {
        parent: all ? undefined : { entity: parent.entity, id: parent.key, navigation },
        opened: new Set(linked),
        onRecord: (row, entity, id) => toggle(row, `${entity}#${id}`),
        onList: (row, target) => toggle(row, listId(`${item.entity}#${row}`, target.name), target.targetEntity),
      };
      return {
        ...box, rows: [],
        title: all ? shortName(item.entity!) : navigation,
        subtitle: all ? "list" : `of ${shortName(parent.entity)} #${parent.key}`,
        link: all ? recordsPath(item.entity!, query) : null,
        list: { entity: item.entity!, query, graph, onChange, linked },
      };
    }

    const { entity: name, key: id } = parseRecord(item.id);
    const data = query?.data;
    let rows: Row[] = failed ?? [{ kind: "text", text: "Loading and checking…" }];
    if (data) {
      const group = (title: string, list: Row[]): Row[] => {
        if (!list.length) return [];
        // Every group starts collapsed
        const collapsed = !canvas.toggled?.includes(`${item.id}|${title}`);
        const wrong = list.filter((r) => r.kind === "computed" && !r.computed.consistent && !r.computed.error).length;
        const hidden = collapsed ? list.flatMap((r) => (r.kind === "navigation" ? [r.navigation.name] : [])) : [];
        return [{ kind: "group", title, count: list.length, wrong, collapsed, hidden }, ...(collapsed ? [] : list)];
      };
      const navigations = data.navigations.map((n): Row => {
        const target = !n.canOpen ? null : n.collection ? listId(item.id, n.name)
          : n.reference ? recordId({ entity: n.entity, key: n.reference.key }) : null;
        // A record already on the canvas is linked without opening it again
        return { kind: "navigation", navigation: n, target, open: !!target && (n.collection ? openedBy(target, `${item.id}|${n.name}`) : has(target)) };
      });
      rows = [
        ...group("Computeds", data.computeds.map((c): Row => ({ kind: "computed", computed: c }))),
        ...group("Navigations", navigations),
        ...group("Properties", data.properties.map((p): Row => ({ kind: "property", ...p }))),
      ];
    }
    return {
      ...box, title: `${shortName(name)} #${id}`, subtitle: data?.label ?? "",
      link: `/${encodeURIComponent(name)}/items/${encodeURIComponent(id)}`, rows,
    };
  };

  // Boxes keep their place; only new ones are positioned, once they have something to measure
  useEffect(() => {
    const boxes = new Map(canvas.items.map((item) => [item.id, boxOf(item)]));
    const heights = new Map([...boxes].map(([id, data]) => [id, heightOf(data)]));
    const widths = new Map([...boxes].map(([id, data]) => [id, widthOf(data)]));
    const positions = { ...canvas.positions };
    let placed = false;
    for (const item of canvas.items) {
      if (positions[item.id] || loaded.get(item.id)?.isLoading) continue;
      positions[item.id] = place(positions, heights, widths, item.id, item);
      placed = true;
    }
    if (placed) {
      setCanvas((c) => ({ ...c, positions }));
      setTimeout(() => void flow?.fitView({ padding: 0.05, maxZoom: 1, duration: 300 }), 100);
      return;
    }
    setNodes(canvas.items.filter((item) => positions[item.id]).map((item) => ({
      id: item.id, type: "box", position: positions[item.id], data: boxes.get(item.id)!,
      width: widthOf(boxes.get(item.id)!), height: heights.get(item.id)!,
    })));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [canvas, version, picked, flow]);

  const edges: Edge[] = [];
  const marker = { type: MarkerType.ArrowClosed, color: "#90a4ae", markerUnits: "userSpaceOnUse", width: 22, height: 22 };
  const link = (source: string, row: string, target: string) => edges.push({
    id: `${source}>${row}>${target}`, source, sourceHandle: `row:${row}`, target, markerEnd: marker, style: { stroke: "#90a4ae" },
  });
  for (const item of canvas.items) {
    const data = loaded.get(item.id)?.data;
    if (item.list) {
      for (const other of canvas.items) {
        for (const opener of other.openers) {
          if (opener.startsWith(`${item.id}|`)) link(item.id, opener.slice(item.id.length + 1), other.id);
        }
      }
    } else if (data) {
      for (const n of data.navigations) {
        const target = n.collection ? listId(item.id, n.name) : n.reference ? recordId({ entity: n.entity, key: n.reference.key }) : "";
        if (!has(target) || target === item.id) continue;
        // A child opened from its parent's list is already linked to it
        if (!n.collection && item.openers.some((o) => o.startsWith(`${target}/`))) continue;
        link(item.id, n.name, target);
      }
    }
  }

  const onClick = (event: React.MouseEvent, node: Node<BoxData>) => {
    const target = event.target as Element;
    const at = (name: string) => target.closest(`[data-${name}]`)?.getAttribute(`data-${name}`);
    if (target.closest("[data-close]")) { setCanvas((c) => close(c, node.id, edges)); setPicked(null); return; }
    const title = at("group");
    if (title) {
      const id = `${node.id}|${title}`;
      setCanvas((c) => ({ ...c, toggled: c.toggled?.includes(id) ? c.toggled.filter((x) => x !== id) : [...(c.toggled ?? []), id] }));
      return;
    }
    const computed = at("computed");
    if (computed) { setPicked({ box: node.id, member: computed }); return; }

    const navigation = at("navigation");
    if (navigation) {
      const row = node.data.rows.find((r) => r.kind === "navigation" && r.navigation.name === navigation) as Extract<Row, { kind: "navigation" }>;
      const { name, entity, collection, count, reference } = row.navigation;
      const target = row.target;
      if (!target || (collection ? !count : !reference)) return;
      const opener = `${node.id}|${name}`;
      setCanvas((c) => (openedBy(target, opener) ? collapse(c, target, opener) : open(c, target, opener, collection ? entity : undefined)));
    }
  };

  const details = picked && loaded.get(picked.box)?.data?.computeds.find((c) => c.member === picked.member);
  const definition = picked && computeds.find((c) => c.entity === parseRecord(picked.box).entity && c.member === picked.member);

  return (
    <Stack sx={{ height: `calc(100vh - ${BAR_HEIGHT}px)` }} p={2} spacing={1.5}>
      <Stack direction="row" sx={{ flexGrow: 1, minHeight: 0 }}>
        <Box sx={{ flexGrow: 1, border: "1px solid #ddd", borderRadius: 2, minWidth: 0, position: "relative" }}>
          {/* Over the canvas, so it does not push it down while loading */}
          {queries.some((q) => q.isFetching) && <LinearProgress sx={{ position: "absolute", top: 0, left: 8, right: 8, zIndex: 5 }} />}
          {!canvas.items.length && (
            <Typography color="text.secondary" sx={{ position: "absolute", inset: 0, display: "flex", alignItems: "center", justifyContent: "center" }}>
              Add a record or a list, then click through it to walk the data.
            </Typography>
          )}
          <ReactFlow<Node<BoxData>, Edge> nodes={nodes} edges={edges} nodeTypes={nodeTypes} minZoom={0.1} nodesConnectable={false}
            onInit={setFlow} onNodeClick={onClick}
            defaultViewport={viewport ?? undefined} onMoveEnd={(_, v) => sessionStorage.setItem(viewportKey, JSON.stringify(v))} onPaneClick={() => setPicked(null)}
            onNodesChange={(changes) => setNodes((n) => applyNodeChanges(changes, n))}
            onNodeDragStop={(_, node) => setCanvas((c) => ({ ...c, positions: { ...c.positions, [node.id]: node.position } }))}>
            <Background />
            <Controls showInteractive={false} />
            <Panel position="top-left">
              <Stack direction="row" spacing={1}>
                <AddMenu entities={ents.map((e) => e.name)}
                  onRecord={(entity, key) => setCanvas((c) => open(c, `${entity}#${key}`, null))}
                  computed={new Set(computeds.map((c) => c.entity))}
                  onList={(entity, onlyInconsistent) => setCanvas((c) =>
                    addList(c, entity, onlyInconsistent ? { inconsistentMember: ANY, since: period.since } : {}))} />
                <Button color="inherit" startIcon={<RefreshIcon />} sx={TOOL} title="Read and check everything again" disabled={!canvas.items.length}
                  onClick={() => void queryClient.invalidateQueries(["ents"])}>Refresh</Button>
                <Button color="inherit" startIcon={<DeleteSweepIcon />} sx={TOOL} title="Remove every box from the graph" disabled={!canvas.items.length}
                  onClick={() => { setCanvas({ items: [], positions: {} }); setPicked(null); }}>Clear</Button>
              </Stack>
            </Panel>
          </ReactFlow>
        </Box>

        {picked && details && (
          <RightPanel>
            <Stack p={2.5} spacing={2} sx={{ flexGrow: 1, minHeight: 0, overflowY: "auto", border: "1px solid #ddd", borderRadius: 2 }}>
              <Stack direction="row" justifyContent="space-between" alignItems="flex-start">
                <Box>
                  <Typography variant="caption" color="text.secondary">{shortName(parseRecord(picked.box).entity)} #{parseRecord(picked.box).key}</Typography>
                  <Typography variant="h6">{picked.member}</Typography>
                </Box>
                <IconAction title="Close" onClick={() => setPicked(null)}><CloseIcon /></IconAction>
              </Stack>
              {details.error ? (
                <Typography color="warning.main" variant="body2">{details.error}</Typography>
              ) : (
                <Box>
                  <Typography variant="body2">Saved: {details.stored ?? "—"}</Typography>
                  <Typography variant="body2" color={details.consistent ? "text.secondary" : "error"}>
                    {details.consistent ? "Matches the computed value" : `Should be: ${details.expected ?? "—"}`}
                  </Typography>
                </Box>
              )}
              {definition && (
                <ExpressionView computed={definition} title={`${shortName(definition.entity)}.${definition.member}`} />
              )}
            </Stack>
          </RightPanel>
        )}
      </Stack>
    </Stack>
  );
}
