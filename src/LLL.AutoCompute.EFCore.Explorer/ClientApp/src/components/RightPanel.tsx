import { Box } from "@mui/material";
import { useRef, useState } from "react";

const WIDTH_KEY = "autocompute:panel-width";
const DEFAULT_WIDTH = 380;
const MIN_WIDTH = 300;

// What is at the right of the graph, as wide as it was last dragged to
export function RightPanel({ children }: { children: React.ReactNode }) {
  const [width, setWidth] = useState(() => Number(localStorage.getItem(WIDTH_KEY)) || DEFAULT_WIDTH);
  const panel = useRef<HTMLDivElement>(null);

  const drag = (e: React.PointerEvent) => {
    if (!e.currentTarget.hasPointerCapture(e.pointerId)) return;
    const wanted = panel.current!.getBoundingClientRect().right - e.clientX;
    setWidth(Math.round(Math.max(MIN_WIDTH, Math.min(wanted, window.innerWidth * 0.7))));
  };

  return (
    <>
      <Box role="separator" aria-orientation="vertical" title="Drag to resize"
        onPointerDown={(e) => { e.preventDefault(); e.currentTarget.setPointerCapture(e.pointerId); }}
        onPointerMove={drag}
        onLostPointerCapture={() => localStorage.setItem(WIDTH_KEY, String(width))}
        sx={{
          width: 12, flexShrink: 0, cursor: "col-resize", touchAction: "none", display: "flex", justifyContent: "center",
          alignItems: "center", "&::after": { content: '""', width: 4, height: 40, borderRadius: 2, bgcolor: "#ddd" },
          "&:hover::after, &:active::after": { bgcolor: "primary.main" },
        }} />
      <Box ref={panel} sx={{ width, flexShrink: 0, display: "flex", flexDirection: "column" }}>{children}</Box>
    </>
  );
}
