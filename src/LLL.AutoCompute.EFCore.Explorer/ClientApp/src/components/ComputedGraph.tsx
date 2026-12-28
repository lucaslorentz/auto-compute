import AccountTreeIcon from "@mui/icons-material/AccountTree";
import TableRowsIcon from "@mui/icons-material/TableRows";
import { Background, Controls, MarkerType, Panel, ReactFlow, type Edge, type Node, type NodeChange, type ReactFlowInstance } from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { Autocomplete, Box, Button, LinearProgress, MenuItem, Stack, TextField, ToggleButton, ToggleButtonGroup, Tooltip, Typography } from "@mui/material";
import { useEffect, useMemo, useState } from "react";
import { useQuery } from "react-query";
import { useSearchParams } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel } from "../models";
import { resultKey } from "../results";
import { ComputedDrawer, shortName, StateChips, statusOf, useChecks, type State } from "./checks";
import { RightPanel } from "./RightPanel";
import { ComputedTable } from "./ComputedTable";
import { usePeriod } from "./Period";
import { BAR_HEIGHT } from "./AppShell";
import { COLUMNS, type Edge_, HEIGHT, type Level, type NodeData, READ_HEIGHT, type Section, WIDTH, boxHeight, buildEdges, focusEdges, loopLanes, pack, related, rootsOf } from "./graphLayout";
import { GraphMenus } from "./GraphMenus";
import { SidePanel } from "./GraphOverview";
import { edgeTypes, nodeTypes } from "./graphNodes";

type Positions = Record<string, { x: number; y: number }>;

const MOVED_KEY = "explorer.graphMoved";

// Where nodes were dragged to, for each view of the graph, kept while the browser tab is open
function useMovedNodes(view: string) {
  const [all, setAll] = useState<Record<string, Positions>>(() => JSON.parse(sessionStorage.getItem(MOVED_KEY) ?? "{}"));
  useEffect(() => sessionStorage.setItem(MOVED_KEY, JSON.stringify(all)), [all]);
  const onNodesChange = (changes: NodeChange[]) => {
    const moved = changes.flatMap((c) => (c.type === "position" && c.position ? [[c.id, c.position] as const] : []));
    if (moved.length) setAll((a) => ({ ...a, [view]: { ...a[view], ...Object.fromEntries(moved) } }));
  };
  const resetPositions = () => setAll(({ [view]: _, ...rest }) => rest);
  return { moved: all[view], onNodesChange, resetPositions };
}

export function ComputedGraph() {
  const computedsQuery = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`));
  const [period] = usePeriod();
  const { results, running, check, stop, lastCheck } = useChecks(period);
  // View and traced record live in the URL, so a screen can be shared
  const [search, setSearch] = useSearchParams();
  const stateFilter = search.get("state") as State | null;
  const focus = search.get("focus");
  // What comes along with the focus: one level on each side when not set
  const up = (search.get("inputs") ?? "1") as Level;
  const down = (search.get("outputs") ?? "1") as Level;
  // The clicked node narrows what the filter shows, without changing the filter
  const picked = search.get("node");
  // What is drawn besides computeds, as "properties,navigations"
  const shownKinds = search.get("show") ?? "";
  const grouped = search.get("group") === "entity";
  const table = search.get("view") === "table";
  const setParam = (changes: Record<string, string | null>) => {
    const next = new URLSearchParams(search);
    Object.entries(changes).forEach(([k, v]) => (v ? next.set(k, v) : next.delete(k)));
    // Each change is a history entry, so back undoes it
    if (next.toString() !== search.toString()) setSearch(next);
  };
  const [hovered, setHovered] = useState<string | null>(null);
  const [flow, setFlow] = useState<ReactFlowInstance<Node<NodeData>, Edge> | null>(null);

  const { moved, onNodesChange, resetPositions } = useMovedNodes(`${grouped}|${shownKinds}|${focus ?? ""}|${up}|${down}|${stateFilter ?? ""}`);

  const computeds = computedsQuery.data;
  const selected = computeds?.find((c) => resultKey(c.entity, c.member) === picked) ?? null;

  // Where each computed stood in the last check
  const status = useMemo(() => new Map((computeds ?? []).map((c): [string, { state: State; detail: string }] => {
    const id = resultKey(c.entity, c.member);
    return [id, statusOf(results[id])];
  })), [computeds, results]);

  // What is on the canvas and where. Hovering only restyles it, so it is computed apart
  const layout = useMemo(() => {
    if (!computeds) return null;
    const { edges, ancestors } = buildEdges(computeds);
    const computedKeys = new Set(computeds.map((c) => resultKey(c.entity, c.member)));
    const read = new Map<string, { entity: string; member: string; isNavigation: boolean; readers: Set<string> }>();
    // Only computeds are drawn, unless every field is asked for or one is in the filter
    const filtered = focus?.split(",") ?? [];
    const wanted = new Set(filtered);
    for (const c of computeds) {
      let reads = (c.dependencies ?? []).filter((d) => !computedKeys.has(resultKey(d.entityName, d.memberName)));
      // A field in the filter is drawn even when its kind is off
      reads = reads.filter((d) => shownKinds.includes(d.isNavigation ? "navigations" : "properties")
        || wanted.has(resultKey(d.entityName, d.memberName)));
      for (const d of reads) {
        const id = resultKey(d.entityName, d.memberName);
        const found = read.get(id) ?? { entity: d.entityName, member: d.memberName, isNavigation: d.isNavigation, readers: new Set<string>() };
        found.readers.add(resultKey(c.entity, c.member));
        read.set(id, found);
      }
    }
    const inputNodes = read;
    const inputEdges: Edge_[] = [...read].flatMap(([source, item]) => [...item.readers].map((target) => ({ source, target })));
    let allEdges = [...edges, ...inputEdges];

    // The filter, a traced record or a state narrows the canvas to what matters
    const written = computeds.flatMap((c) => (c.dependencies ?? [])
      .map((d) => ({ source: resultKey(d.entityName, d.memberName), target: resultKey(c.entity, c.member) })));
    const keep = filtered.length ? related(rootsOf(filtered, computeds), allEdges, { dependencies: up, dependents: down }, written) : null;
    const shown = computeds.filter((c) => {
      const id = resultKey(c.entity, c.member);
      const s = status.get(id)!;
      return (!keep || keep.has(id)) && (!stateFilter || s.state === stateFilter);
    });
    const shownKeys = new Set(shown.map((c) => resultKey(c.entity, c.member)));
    if (filtered.length && !(up === "all" && down === "all")) {
      allEdges = focusEdges(rootsOf(filtered, computeds), allEdges, written, { dependencies: up, dependents: down });
    }
    allEdges = allEdges.filter((e) => shownKeys.has(e.target) && (shownKeys.has(e.source) || inputNodes.has(e.source)));
    const connected = new Set(allEdges.flatMap((e) => [e.source, e.target]));

    if (grouped) {
      const rows = new Map<string, { key: string; member: string; section: Section; computed: boolean }[]>();
      const owner = new Map<string, string>();
      const add = (entity: string, key: string, member: string, section: Section) => {
        owner.set(key, entity);
        rows.set(entity, [...(rows.get(entity) ?? []), { key, member, section, computed: section === "Computeds" }]);
      };
      // What is read comes first within a box, so most arrows inside it point down
      [...shown]
        .sort((a, b) => ancestors(resultKey(a.entity, a.member)).size - ancestors(resultKey(b.entity, b.member)).size || a.member.localeCompare(b.member))
        .forEach((c) => add(c.entity, resultKey(c.entity, c.member), c.member, "Computeds"));
      // Properties, then navigations, each by name
      for (const [id, input] of [...inputNodes].sort(([, a], [, b]) => Number(a.isNavigation) - Number(b.isNavigation) || a.member.localeCompare(b.member))) {
        if (connected.has(id)) add(input.entity, id, input.member, input.isNavigation ? "Navigations" : "Properties");
      }

      // Which boxes depend on which, one link per pair, whether or not the fields involved are drawn
      const pairs = new Map<string, { source: string; target: string; both: boolean }>();
      for (const c of shown) {
        for (const d of c.dependencies ?? []) {
          if (d.entityName === c.entity || !rows.has(d.entityName)) continue;
          const back = pairs.get(`${c.entity}>${d.entityName}`);
          if (back) back.both = true;
          else pairs.set(`${d.entityName}>${c.entity}`, { source: d.entityName, target: c.entity, both: false });
        }
      }
      const between = [...pairs.values()];
      const boxSize = (id: string) => ({ width: WIDTH, height: boxHeight(rows.get(id)!) });
      const { positions } = pack(new Set(rows.keys()), between, boxSize);
      return { positions, edges: allEdges, shown, inputNodes, ancestors, independent: 0, top: 0, rows, owner, pairs: between };
    }

    const sizeOf = (id: string) => ({ width: WIDTH, height: inputNodes.has(id) ? READ_HEIGHT : HEIGHT });
    const { positions, bottom } = pack(connected, allEdges, sizeOf);

    // Computeds with nothing to link to go in a compact block, by entity
    const independent = shown.map((c) => resultKey(c.entity, c.member)).filter((id) => !connected.has(id)).sort();
    const top = connected.size ? bottom + 64 : 28;
    independent.forEach((id, i) => positions.set(id, { x: (i % COLUMNS) * (WIDTH + 16), y: top + Math.floor(i / COLUMNS) * (HEIGHT + 12) }));

    return { positions, edges: allEdges, shown, inputNodes, ancestors, independent: independent.length, top, rows: null, owner: null, pairs: null };
  }, [computeds, shownKinds, grouped, focus, up, down, stateFilter, status]);

  const nodes = useMemo(() => {
    if (!layout) return { nodes: [], edges: [] };
    // What the pointer is on, or else what was clicked, stands out from the rest
    const lit = hovered ?? picked;
    const highlighted = lit ? related(rootsOf([lit], computeds ?? []), layout.edges) : null;
    const faded = (id: string) => !!highlighted && !highlighted.has(id);

    const filtered = new Set(focus?.split(","));
    const nodes: Node<NodeData>[] = layout.rows ? [] : layout.shown.map((c) => {
      const id = resultKey(c.entity, c.member);
      const own = status.get(id)!;
      // Where a problem starts: nothing it depends on is wrong
      const origin = own.state === "bad" && ![...layout.ancestors(id)].some((a) => status.get(a)?.state === "bad");
      return {
        id, type: "computed", position: layout.positions.get(id)!, width: WIDTH, height: HEIGHT,
        data: { entity: c.entity, member: c.member, state: own.state, detail: own.detail, origin, faded: faded(id), chosen: filtered.has(id) || filtered.has(c.entity) },
      };
    });
    for (const [entity, rows] of layout.rows ?? []) {
      nodes.push({
        id: entity, type: "entity", position: layout.positions.get(entity)!, width: WIDTH, height: boxHeight(rows),
        data: {
          entity, member: "", state: "unknown", detail: "", origin: false, faded: false, chosen: filtered.has(entity),
          rows: rows.map((r) => ({
            ...r, faded: faded(r.key), chosen: filtered.has(r.key),
            state: status.get(r.key)?.state ?? "unknown", detail: status.get(r.key)?.detail ?? "",
          })),
        },
      });
    }
    for (const [id, input] of layout.rows ? [] : layout.inputNodes) {
      const position = layout.positions.get(id);
      if (!position) continue;
      nodes.push({
        id, type: "read", position, width: WIDTH, height: READ_HEIGHT,
        data: { entity: input.entity, member: input.member, state: "unknown", detail: input.isNavigation ? "relationship" : "", origin: false, faded: faded(id), chosen: filtered.has(id) },
      });
    }
    if (layout.independent) {
      nodes.push({
        id: "section:independent", type: "section", position: { x: 0, y: layout.top - 28 }, selectable: false, draggable: false, width: WIDTH * 2, height: 22,
        data: { entity: "", member: up === "none" || down === "none" ? "No links shown" : "Not linked to other computeds", state: "unknown", detail: "", origin: false, faded: !!highlighted, chosen: false },
      });
    }

    const lanes = layout.rows ? loopLanes(layout.rows, layout.owner!, layout.edges) : null;
    const narrowed = !!focus;
    const detailed = !layout.rows || narrowed
      ? layout.edges
      : highlighted ? layout.edges.filter((e) => highlighted.has(e.source) && highlighted.has(e.target)) : [];
    const overview: Edge[] = (narrowed ? [] : layout.pairs ?? []).map((pair) => {
      const color = "#90a4ae";
      const marker = { type: MarkerType.ArrowClosed, color, markerUnits: "userSpaceOnUse", width: 22, height: 22 };
      return {
        id: `box:${pair.source}>${pair.target}`, source: pair.source, sourceHandle: "box-out", target: pair.target, targetHandle: "box-in",
        markerEnd: marker, markerStart: pair.both ? marker : undefined,
        style: { stroke: color, strokeWidth: 1.5, opacity: highlighted ? 0.08 : 0.7 },
      };
    });
    const edges: Edge[] = detailed.map((e) => {
      const bad = status.get(e.source)?.state === "bad" && status.get(e.target)?.state === "bad";
      const on = !!highlighted && highlighted.has(e.source) && highlighted.has(e.target);
      const color = bad ? "#d32f2f" : on ? "#1976d2" : "#b0bec5";
      return {
        id: `${e.source}>${e.target}`,
        ...(lanes && layout.owner!.get(e.source) === layout.owner!.get(e.target) && { type: "loop", data: { lane: lanes.get(e.source)! } }),
        ...(layout.owner
          ? {
              source: layout.owner.get(e.source)!, sourceHandle: `out:${e.source}`, target: layout.owner.get(e.target)!,
              targetHandle: `${layout.owner.get(e.source) === layout.owner.get(e.target) ? "loop" : "in"}:${e.target}`,
            }
          : { source: e.source, target: e.target }),
        markerEnd: { type: MarkerType.ArrowClosed, color, markerUnits: "userSpaceOnUse", width: 22, height: 22 },
        style: { stroke: color, strokeWidth: bad || on ? 2 : 1, opacity: highlighted && !on ? 0.06 : 1 },
      };
    });
    return { nodes, edges: [...overview, ...edges] };
  }, [computeds, layout, status, hovered, focus, picked, up, down]);

  // Frame the graph again when what is on it changes. Results arriving rebuild the layout without moving anything,
  // and must not undo the zoom and pan
  const framed = [...layout?.positions ?? []].map(([id, p]) => `${id}:${p.x},${p.y}`).join(";");
  useEffect(() => {
    const timer = setTimeout(() => void flow?.fitView({ padding: 0.04, maxZoom: 1.1 }), 100);
    return () => clearTimeout(timer);
  }, [framed, flow]);

  if (!computeds || !layout) return <LinearProgress />;

  const checkAll = () => {
    void check(layout.shown);
  };

  const entities = [...new Set(computeds.map((c) => c.entity))];
  const options = [
    ...entities.map((e) => ({ id: e, label: shortName(e), group: "Entity" })),
    ...computeds.map((c) => ({ id: resultKey(c.entity, c.member), label: `${shortName(c.entity)}.${c.member}`, group: "Computed" })),
  ];
  const counts = (state: State) => [...status.values()].filter((s) => s.state === state).length;
  const focusedIds = focus?.split(",") ?? [];
  const pick = (id: string | null) => {
    setHovered(null);
    setParam({ node: id });
  };
  const setFilter = (ids: string[]) => {
    setHovered(null);
    setParam({ focus: ids.join(",") || null, node: null, ...(!ids.length && { inputs: null, outputs: null }) });
  };
  const clickNode = (id: string, add: boolean) => {
    if (!add) return pick(id);
    const base = focusedIds.length || !picked ? focusedIds : [picked];
    setFilter(focusedIds.includes(id) ? focusedIds.filter((x) => x !== id) : [...new Set([...base, id])]);
  };
  const fields = new Map(computeds.flatMap((c) => (c.dependencies ?? []).map((d) => [resultKey(d.entityName, d.memberName), d] as const)));
  for (const c of computeds) fields.delete(resultKey(c.entity, c.member));
  options.push(...[...fields].map(([id, d]) => ({ id, label: `${shortName(d.entityName)}.${d.memberName}`, group: "Field" }))
    .sort((a, b) => a.label.localeCompare(b.label)));

  return (
    <Stack sx={{ height: `calc(100vh - ${BAR_HEIGHT}px)` }} p={2} spacing={1.5}>
      <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
        <StateChips value={stateFilter} onChange={(value) => setParam({ state: value })}
          counts={{ bad: counts("bad"), error: counts("error"), ok: counts("ok"), unknown: counts("unknown") }} />
        {running ? (
          // In the row of its Stop button, so nothing below moves while checking
          <Stack direction="row" spacing={1.5} alignItems="center" flexGrow={1} minWidth={240}>
            <LinearProgress variant="determinate" value={(100 * running.done) / running.total} sx={{ flexGrow: 1 }} />
            <Typography variant="caption" noWrap>{running.done + 1}/{running.total} · {shortName(running.current.entity)}.{running.current.member}</Typography>
          </Stack>
        ) : (
          <>
            {lastCheck > 0 && <Typography variant="caption" color="text.secondary">last check {new Date(lastCheck).toLocaleString()}</Typography>}
            <Box flexGrow={1} />
          </>
        )}
        {running ? (
          <Button variant="outlined" color="warning" onClick={stop}>Stop</Button>
        ) : (
          <Tooltip arrow title="Check what is listed in the period, one computed at a time. Changes nothing.">
            <Button variant="contained" onClick={checkAll}>Check {layout.shown.length === computeds.length ? "all computeds" : `${layout.shown.length} computed${layout.shown.length === 1 ? "" : "s"}`}</Button>
          </Tooltip>
        )}
      </Stack>

      <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
        {/* One control: the field and, attached to it, what comes along */}
        <Stack direction="row" alignItems="stretch">
          <Autocomplete multiple size="small" sx={{ minWidth: 340, maxWidth: 700, ...(focus && { "& .MuiOutlinedInput-root": { borderTopRightRadius: 0, borderBottomRightRadius: 0 } }) }} options={options} groupBy={(o) => o.group} disableCloseOnSelect
            value={focusedIds.map((id) => options.find((o) => o.id === id) ?? { id, label: shortName(id), group: "Field" })}
            isOptionEqualToValue={(a, b) => a.id === b.id}
            onChange={(_, chosen) => setFilter(chosen.map((o) => o.id))}
            renderInput={(props) => <TextField {...props} label="Focus on" placeholder="entity, computed or field" />} />
          {focus && ([["inputs", "Inputs", up], ["outputs", "Outputs", down]] as const).map(([side, label, level], i) => (
            <TextField key={side} select size="small" label={label} value={level}
              title={side === "inputs" ? "What the focus is computed from" : "What is recomputed when the focus changes"}
              onChange={(e) => setParam({ [side]: e.target.value === "1" ? null : e.target.value })}
              sx={{ width: 120, ml: "-1px", "& .MuiOutlinedInput-root": { borderRadius: i ? "0 4px 4px 0" : 0, height: "100%" } }}>
              <MenuItem value="none">None</MenuItem>
              <MenuItem value="1">1 level</MenuItem>
              <MenuItem value="all">All</MenuItem>
            </TextField>
          ))}
        </Stack>
        <ToggleButtonGroup size="small" exclusive value={table ? "table" : "graph"} sx={{ height: 40 }}
          onChange={(_, value: string | null) => value && setParam({ view: value === "table" ? "table" : null })}>
          <ToggleButton value="graph" title="Graph" aria-label="Graph" sx={{ px: 1.5 }}><AccountTreeIcon fontSize="small" /></ToggleButton>
          <ToggleButton value="table" title="Table" aria-label="Table" sx={{ px: 1.5 }}><TableRowsIcon fontSize="small" /></ToggleButton>
        </ToggleButtonGroup>
      </Stack>

      <Stack direction="row" sx={{ flexGrow: 1, minHeight: 0 }}>
      <Box sx={{ flexGrow: 1, border: "1px solid #ddd", borderRadius: 2, minWidth: 0, ...(table && { overflow: "auto" }) }}>
          {table ? (
            <ComputedTable computeds={layout.shown} results={results} running={running?.current ?? null} picked={picked}
              onPick={pick} onCheck={(c) => void check([c])} />
          ) : (
          <ReactFlow<Node<NodeData>, Edge>
            nodes={nodes.nodes.map((n) => ({ ...n, position: moved?.[n.id] ?? n.position, measured: { width: n.width, height: n.height } }))} edges={nodes.edges} nodeTypes={nodeTypes} edgeTypes={edgeTypes} minZoom={0.1} nodesConnectable={false}
            onNodesChange={onNodesChange} nodeDragThreshold={4}
            onInit={setFlow}
            onNodeMouseEnter={(_, node) => node.type !== "section" && node.type !== "entity" && setHovered(node.id)}
            onNodeMouseMove={(event, node) => node.type === "entity" && setHovered((event.target as Element).closest("[data-row]")?.getAttribute("data-row") ?? null)}
            onNodeMouseLeave={() => setHovered(null)}
            onNodeClick={(event, node) => node.type !== "section" && clickNode(
              (event.target as Element).closest("[data-row]")?.getAttribute("data-row") ?? node.id,
              event.metaKey || event.ctrlKey || event.shiftKey)}
            multiSelectionKeyCode={null} selectionKeyCode={null}
            onPaneClick={() => picked && pick(null)}
            onNodeDoubleClick={(event, node) => node.type !== "section" && setFilter([(event.target as Element).closest("[data-row]")?.getAttribute("data-row") ?? node.id])}
            zoomOnDoubleClick={false}
          >
            <Background />
            <Controls showInteractive={false} />
            <Panel position="top-left">
              <GraphMenus grouped={grouped} kinds={shownKinds.split(",").filter(Boolean)} onReset={moved && resetPositions}
                onGrouped={(value) => setParam({ group: value ? "entity" : null })}
                onKinds={(kinds) => setParam({ show: kinds.join(",") || null })} />
            </Panel>
          </ReactFlow>
          )}
      </Box>

      {(selected || !table) && (
        <RightPanel>
          {selected ? (
            <ComputedDrawer docked computed={selected} period={period} onClose={() => pick(null)} onIsolate={() => setFilter([picked!])} />
          ) : (
            <SidePanel
              title={picked ? options.find((o) => o.id === picked)?.label ?? picked : null}
              onClose={() => pick(null)} onIsolate={() => setFilter([picked!])}
              computeds={layout.shown} status={status} onPick={pick} />
          )}
        </RightPanel>
      )}
      </Stack>
    </Stack>
  );
}
