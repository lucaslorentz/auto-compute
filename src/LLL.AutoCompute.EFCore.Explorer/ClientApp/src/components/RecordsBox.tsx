import OpenInNewIcon from "@mui/icons-material/OpenInNew";
import { IconAction } from "./IconAction";
import { Handle, Position, NodeResizer, useUpdateNodeInternals, type Node, type NodeProps } from "@xyflow/react";
import { Box, IconButton, Typography } from "@mui/material";
import CloseIcon from "@mui/icons-material/Close";
import ViewColumnIcon from "@mui/icons-material/ViewColumn";
import { useCallback, useEffect, useRef, useState } from "react";
import { NavLink } from "react-router-dom";
import type { ComputedValue, Related } from "./recordData";
import { colors } from "./checks";
import { ColumnsMenu, InconsistentToggle, RecordsTable, type GraphActions, type RecordsQuery } from "./RecordsTable";
import { type Point, type Size, close, open } from "./recordsCanvas";

export type Row =
  // A collapsed group keeps the arrows of its hidden rows, on its title
  | { kind: "group"; title: string; count: number; wrong: number; collapsed: boolean; hidden: string[] }
  | { kind: "computed"; computed: ComputedValue }
  | { kind: "navigation"; navigation: Related; open: boolean; target: string | null }
  | { kind: "property"; name: string; value: string | null }
  | { kind: "text"; text: string; error?: boolean };

export interface BoxData extends Record<string, unknown> {
  title: string; subtitle: string; link: string | null; rows: Row[]; picked: string | null;
  list?: { entity: string; query: RecordsQuery; graph: GraphActions; onChange: (patch: Partial<RecordsQuery>) => void; linked: string[] };
  // Set once the box was resized by hand
  size?: Size; onResize?: (box: Size & Point) => void;
}

const WIDTH = 300;

const LIST_SIZE = { width: 640, height: 440 };

const HEADER_HEIGHT = 46;

const ROW_HEIGHT = 24;

// Past this the box scrolls
const MAX_BODY = ROW_HEIGHT * 14;

function RowView({ row, picked }: { row: Row; picked: string | null }) {
  const base = { height: ROW_HEIGHT, px: 1.25, display: "flex", alignItems: "center", gap: 1, borderTop: "1px solid #eceff1" } as const;
  const text = (value: string, extra?: object) => (
    <Typography variant="body2" noWrap color="text.secondary" flexGrow={1} textAlign="right" {...extra}>{value}</Typography>
  );

  if (row.kind === "group") {
    return (
      <Box data-group={row.title} sx={{ ...base, position: "sticky", top: 0, zIndex: 1, bgcolor: "#f5f7f8", cursor: "pointer" }}>
        <Typography variant="body2" color="text.secondary" width={10}>{row.collapsed ? "▸" : "▾"}</Typography>
        <Typography fontSize={10} fontWeight={700} color="text.secondary" textTransform="uppercase">{row.title} ({row.count})</Typography>
        {row.wrong > 0 && (
          <Typography fontSize={11} fontWeight={700} color="error" flexGrow={1} textAlign="right">{colors.bad.icon} {row.wrong} wrong</Typography>
        )}
      </Box>
    );
  }
  if (row.kind === "computed") {
    const c = row.computed;
    const state = c.error ? "error" : c.consistent ? "ok" : "bad";
    const value = c.error ? "could not check" : c.consistent ? c.stored ?? "—" : `${c.stored ?? "—"} → ${c.expected ?? "—"}`;
    return (
      <Box data-computed={c.member} title={c.error ?? `${c.member}: ${value}`} sx={{
        ...base, cursor: "pointer", bgcolor: state === "ok" ? undefined : colors[state].background,
        ...(picked === c.member && { outline: "2px solid #1976d2", outlineOffset: -2 }),
      }}>
        <Typography variant="body2" fontWeight={700} color={colors[state].main}>{colors[state].icon}</Typography>
        <Typography variant="body2" noWrap flexShrink={0} maxWidth="55%">{c.member}</Typography>
        {text(value, state === "bad" ? { color: "error", fontWeight: 700 } : undefined)}
      </Box>
    );
  }
  if (row.kind === "navigation") {
    const n = row.navigation;
    const empty = n.collection ? !n.count : !n.reference;
    const value = n.collection ? `(${n.count})` : n.reference ? `${n.reference.label} #${n.reference.key}` : "—";
    return (
      <Box data-navigation={row.target ? n.name : undefined} title={`${n.name}: ${value}`} sx={{
        ...base, position: "relative", cursor: row.target && !empty ? "pointer" : "default", "&:hover": row.target && !empty ? { bgcolor: "#e3f2fd" } : {},
      }}>
        <Typography variant="body2" color="text.secondary" width={10}>{empty || !row.target ? "" : row.open ? "▾" : "▸"}</Typography>
        <Typography variant="body2" noWrap flexShrink={0} maxWidth="55%" color="primary">{n.name}</Typography>
        {text(value)}
      </Box>
    );
  }
  if (row.kind === "property") {
    return (
      <Box title={`${row.name}: ${row.value ?? "—"}`} sx={base}>
        <Typography variant="body2" noWrap flexShrink={0} maxWidth="55%" color="text.secondary" fontStyle="italic">{row.name}</Typography>
        {text(row.value ?? "—")}
      </Box>
    );
  }
  return <Box sx={base}><Typography variant="body2" noWrap title={row.text} color={row.error ? "error" : "text.secondary"}>{row.text}</Typography></Box>;
}

function BoxNode({ id, data }: NodeProps<Node<BoxData>>) {
  // Arrows follow their row while the box scrolls, and stop at its edges when the row is out of view
  const [scroll, setScroll] = useState(0);
  // Kept here while dragging, so only this box redraws; saved when the drag ends
  const [live, setLive] = useState<Size>();
  useEffect(() => setLive(undefined), [data.size]);
  const size = live ?? data.size ?? (data.list ? LIST_SIZE : undefined);
  const maxBody = size ? size.height - HEADER_HEIGHT : MAX_BODY;
  const updateNodeInternals = useUpdateNodeInternals();
  useEffect(() => updateNodeInternals(id), [id, scroll, data.rows, size, updateNodeInternals]);
  const box = useRef<HTMLDivElement>(null);
  // In a list the arrows leave from wherever the table drew each row, within what is in view
  const [rowTops, setRowTops] = useState<Record<string, number>>({});
  const measure = useCallback(() => {
    const root = box.current;
    const scroller = root?.querySelector<HTMLElement>("[data-scroll]");
    if (!root || !scroller) return;
    const offset = (element: HTMLElement) => {
      let top = 0;
      for (let e: HTMLElement | null = element; e && e !== root; e = e.offsetParent as HTMLElement | null) top += e.offsetTop;
      return top;
    };
    const first = offset(scroller);
    const tops = Object.fromEntries([...root.querySelectorAll<HTMLElement>("[data-item]")].map((row) => [
      row.dataset.item!,
      Math.min(Math.max(offset(row) - scroller.scrollTop + row.offsetHeight / 2, first), first + scroller.clientHeight),
    ]));
    setRowTops((old) => (JSON.stringify(old) === JSON.stringify(tops) ? old : tops));
  }, []);
  useEffect(() => {
    const root = box.current;
    if (!data.list || !root) return;
    const changes = new MutationObserver(measure);
    changes.observe(root, { childList: true, subtree: true });
    root.addEventListener("scroll", measure, true);
    measure();
    return () => { changes.disconnect(); root.removeEventListener("scroll", measure, true); };
  }, [!!data.list, measure]);
  useEffect(measure, [size?.width, size?.height, measure]);
  useEffect(() => updateNodeInternals(id), [rowTops, data.list?.linked.join(), id, updateNodeInternals]);
  const handles = data.list
    ? data.list.linked.map((handle) => ({ handle, top: rowTops[handle] ?? HEADER_HEIGHT / 2 }))
    : data.rows.flatMap((row, i) => {
      const names = row.kind === "navigation" ? [row.navigation.name] : row.kind === "group" ? row.hidden : [];
      const middle = i * ROW_HEIGHT + ROW_HEIGHT / 2 - scroll;
      return names.map((handle) => ({ handle, top: HEADER_HEIGHT + Math.min(Math.max(middle, 0), maxBody) }));
    });

  return (
    <Box ref={box} sx={{ position: "relative", width: size?.width ?? WIDTH, height: size?.height, borderRadius: 1.5, border: "1px solid #b0bec5", bgcolor: "#fff" }}>
      <Handle type="target" position={Position.Left} style={{ top: HEADER_HEIGHT / 2, opacity: 0 }} />
      <Box sx={{ height: HEADER_HEIGHT, pl: 1.25, pr: 0.5, display: "flex", alignItems: "center", bgcolor: "#eceff1", borderRadius: "5px 5px 0 0" }}>
        <Box flexGrow={1} minWidth={0}>
          <Typography variant="body2" fontWeight={700} noWrap>{data.title}</Typography>
          <Typography variant="caption" color="text.secondary" noWrap display="block">{data.subtitle}</Typography>
        </Box>
        {data.link && (
          <IconAction title="Open its page in a new tab" component={NavLink} to={data.link} target="_blank" onClick={(e: React.MouseEvent) => e.stopPropagation()}>
            <OpenInNewIcon sx={{ fontSize: 16 }} />
          </IconAction>
        )}
        {data.list && (
          <InconsistentToggle entity={data.list.entity} query={data.list.query} onChange={data.list.onChange} />
        )}
        {data.list && (
          <ColumnsMenu entity={data.list.entity} query={data.list.query} onChange={data.list.onChange}
            button={(openMenu) => <IconButton size="small" title="Columns" onClick={openMenu}><ViewColumnIcon sx={{ fontSize: 16 }} /></IconButton>} />
        )}
        <IconButton size="small" data-close title="Close, along with what was opened from here"><CloseIcon sx={{ fontSize: 16 }} /></IconButton>
      </Box>
      {data.list ? (
        // Its own clicks stay here, or they would reach the box
        <Box sx={{ height: maxBody, cursor: "auto" }} onClick={(e) => e.stopPropagation()}>
          <RecordsTable entity={data.list.entity} query={data.list.query} onChange={data.list.onChange} graph={data.list.graph} />
        </Box>
      ) : (
        <Box className={data.rows.length * ROW_HEIGHT > maxBody ? "nowheel nodrag" : undefined}
          onScroll={(e) => setScroll(e.currentTarget.scrollTop)}
          sx={{ height: size ? maxBody : undefined, maxHeight: maxBody, overflow: "auto" }}>
          {data.rows.map((row, i) => <RowView key={i} row={row} picked={data.picked} />)}
        </Box>
      )}
      {/* Invisible: the outline of the box is what is dragged */}
      <NodeResizer minWidth={data.list ? 420 : 240} minHeight={data.list ? 260 : HEADER_HEIGHT + ROW_HEIGHT * 2}
        onResize={(_, box) => setLive(box)} onResizeEnd={(_, box) => data.onResize?.(box)}
        lineStyle={{ borderColor: "transparent", borderWidth: 4, zIndex: 2 }}
        handleStyle={{ opacity: 0, width: 14, height: 14, zIndex: 3 }} />
      {handles.map((h) => <Handle key={h.handle} type="source" id={`row:${h.handle}`} position={Position.Right} style={{ top: h.top, opacity: 0 }} />)}
    </Box>
  );
}

export const nodeTypes = { box: BoxNode };

export const heightOf = (data: BoxData) => data.size?.height
  ?? (data.list ? LIST_SIZE.height : HEADER_HEIGHT + Math.min(data.rows.length * ROW_HEIGHT, MAX_BODY));

export const widthOf = (data: BoxData) => data.size?.width ?? (data.list ? LIST_SIZE.width : WIDTH);
