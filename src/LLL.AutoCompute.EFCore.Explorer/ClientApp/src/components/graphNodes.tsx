import { BaseEdge, Handle, Position, type Edge, type EdgeProps, type Node, type NodeProps } from "@xyflow/react";
import { Box, Stack, Typography } from "@mui/material";
import { Fragment } from "react";
import { colors, shortName } from "./checks";
import { HEADER_HEIGHT, HEIGHT, type NodeData, READ_HEIGHT, ROW_HEIGHT, SECTION_HEIGHT, WIDTH, sectionTitles } from "./graphLayout";

// Marks what is in the filter, apart from the state colors
const CHOSEN = { outline: "3px solid #1976d2", outlineOffset: 3 };

function ComputedNode({ data }: NodeProps<Node<NodeData>>) {
  const color = colors[data.state];
  return (
    <Box title={`${data.entity}.${data.member}\n${data.detail}`} sx={{
      width: WIDTH, height: HEIGHT, px: 1.25, borderRadius: 1.5, opacity: data.faded ? 0.15 : 1,
      display: "flex", flexDirection: "column", justifyContent: "center", bgcolor: color.background,
      border: `1px solid ${color.main}`, borderLeftWidth: 6,
      boxShadow: data.origin ? `0 0 0 3px ${color.main}` : "none",
      ...(data.chosen && CHOSEN),
    }}>
      <Handle type="target" position={Position.Left} style={{ opacity: 0 }} />
      <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
        <Typography variant="body2" fontWeight={700} noWrap>{data.member}</Typography>
        <Typography variant="body2" fontWeight={700} color={color.main}>{color.icon}</Typography>
      </Stack>
      <Typography variant="caption" color="text.secondary" noWrap>
        {shortName(data.entity)}{data.detail ? ` · ${data.detail}` : ""}
      </Typography>
      <Handle type="source" position={Position.Right} style={{ opacity: 0 }} />
    </Box>
  );
}

// A property or relationship that computeds read, but that is not computed itself
function ReadNode({ data }: NodeProps<Node<NodeData>>) {
  return (
    <Box title={`${data.entity}.${data.member}${data.detail ? ` (${data.detail})` : ""}`} sx={{
      width: WIDTH, height: READ_HEIGHT, px: 1.25, borderRadius: 5, opacity: data.faded ? 0.15 : 1,
      display: "flex", flexDirection: "column", justifyContent: "center", border: "1px dashed #90a4ae", bgcolor: "#fafafa", ...(data.chosen && CHOSEN),
    }}>
      <Typography variant="body2" noWrap lineHeight="16px">{data.member}{data.detail ? " ↗" : ""}</Typography>
      <Typography variant="caption" color="text.secondary" noWrap lineHeight="13px" fontSize={11}>{shortName(data.entity)}</Typography>
      <Handle type="source" position={Position.Right} style={{ opacity: 0 }} />
    </Box>
  );
}

function SectionNode({ data }: NodeProps<Node<NodeData>>) {
  return <Typography variant="subtitle2" color="text.secondary" sx={{ width: WIDTH * 2 }}>{data.member}</Typography>;
}

// An entity with its properties as rows, so arrows still go from one property to another
function EntityNode({ data }: NodeProps<Node<NodeData>>) {
  const rows = data.rows!;
  const titles = sectionTitles(rows);
  return (
    <Box sx={{ width: WIDTH, borderRadius: 1.5, border: "1px solid #b0bec5", bgcolor: "#fff", ...(data.chosen && CHOSEN) }}>
      <Box title={data.entity} sx={{
        height: HEADER_HEIGHT, px: 1.25, display: "flex", alignItems: "center", bgcolor: "#eceff1", borderRadius: "5px 5px 0 0",
        opacity: rows.every((r) => r.faded) ? 0.2 : 1,
      }}>
        <Typography variant="body2" fontWeight={700} noWrap>{shortName(data.entity)}</Typography>
        <Handle type="target" id="box-in" position={Position.Left} style={{ top: HEADER_HEIGHT / 2, opacity: 0 }} />
        <Handle type="source" id="box-out" position={Position.Right} style={{ top: HEADER_HEIGHT / 2, opacity: 0 }} />
      </Box>
      {rows.map((row, i) => {
        const color = colors[row.state];
        const title = titles[i];
        const top = HEADER_HEIGHT + titles.slice(0, i + 1).filter(Boolean).length * SECTION_HEIGHT + i * ROW_HEIGHT + ROW_HEIGHT / 2;
        return (
          <Fragment key={row.key}>
          {title && (
            <Typography fontSize={10} fontWeight={700} color="text.secondary" textTransform="uppercase" lineHeight={`${SECTION_HEIGHT}px`}
              sx={{ height: SECTION_HEIGHT, px: 1.25, bgcolor: "#fafafa", borderTop: "1px solid #eceff1" }}>
              {title}
            </Typography>
          )}
          <Box data-row={row.key} title={`${row.member}${row.detail ? `\n${row.detail}` : ""}`} sx={{
            height: ROW_HEIGHT, px: 1.25, display: "flex", alignItems: "center", justifyContent: "space-between", gap: 1,
            opacity: row.faded ? 0.2 : 1, borderTop: "1px solid #eceff1",
            // A row is clicked on its own, the box is dragged as a whole
            cursor: "pointer", ".react-flow__node.dragging &": { cursor: "grabbing" },
            bgcolor: row.state === "bad" || row.state === "error" ? color.background : undefined,
            ...(row.chosen && { outline: "2px solid #1976d2", outlineOffset: -2 }),
          }}>
            <Typography variant="body2" noWrap color={row.computed ? "text.primary" : "text.secondary"} fontStyle={row.computed ? undefined : "italic"}>
              {row.member}
            </Typography>
            {row.computed && <Typography variant="body2" fontWeight={700} color={color.main}>{color.icon}</Typography>}
            <Handle type="target" id={`in:${row.key}`} position={Position.Left} style={{ top, opacity: 0 }} />
            <Handle type="source" id={`out:${row.key}`} position={Position.Right} style={{ top, opacity: 0 }} />
            <Handle type="target" id={`loop:${row.key}`} position={Position.Right} style={{ top, opacity: 0 }} />
          </Box>
          </Fragment>
        );
      })}
    </Box>
  );
}

// An arrow between two rows of the same box, routed beside it in its own lane
function LoopEdge({ sourceX, sourceY, targetX, targetY, data, style, markerEnd }: EdgeProps<Edge<{ lane: number }>>) {
  const x = Math.max(sourceX, targetX) + 14 + data!.lane * 10;
  const down = targetY > sourceY ? 1 : -1;
  const r = Math.min(8, Math.abs(targetY - sourceY) / 2);
  const path = `M ${sourceX} ${sourceY} H ${x - r} Q ${x} ${sourceY} ${x} ${sourceY + down * r} `
    + `V ${targetY - down * r} Q ${x} ${targetY} ${x - r} ${targetY} H ${targetX}`;
  return <BaseEdge path={path} style={style} markerEnd={markerEnd} />;
}

export const edgeTypes = { loop: LoopEdge };

export const nodeTypes = { computed: ComputedNode, read: ReadNode, section: SectionNode, entity: EntityNode };
