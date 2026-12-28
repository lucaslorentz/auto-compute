import CenterFocusStrongIcon from "@mui/icons-material/CenterFocusStrong";
import CloseIcon from "@mui/icons-material/Close";
import { IconAction, LabelAction } from "./IconAction";
import { Box, Link, Stack, Typography } from "@mui/material";
import type { EntComputedModel } from "../models";
import { resultKey } from "../results";
import { colors, shortName, type State } from "./checks";

// The right side when no computed is open: what needs attention, and how to read the graph
export function SidePanel({ title, onClose, onIsolate, computeds, status, onPick }: {
  title: string | null; onClose: () => void; onIsolate: () => void;
  computeds: EntComputedModel[]; status: Map<string, { state: State; detail: string }>; onPick: (id: string) => void;
}) {
  const of = (state: State) => computeds.map((c) => resultKey(c.entity, c.member)).filter((id) => status.get(id)?.state === state);
  const problems = [...of("bad"), ...of("error")];
  const never = of("unknown").length;

  return (
    <Stack p={2.5} spacing={2} sx={{ flexGrow: 1, minHeight: 0, overflowY: "auto", border: "1px solid #ddd", borderRadius: 2 }}>
      {title ? (
        <>
          <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
            <Typography variant="h6" sx={{ minWidth: 0, overflowWrap: "anywhere" }}>{title}</Typography>
            <IconAction title="Close" onClick={onClose}><CloseIcon /></IconAction>
          </Stack>
          <Box>
            <LabelAction title="Focus on this" onClick={onIsolate} startIcon={<CenterFocusStrongIcon />}>Focus</LabelAction>
          </Box>
        </>
      ) : (
        <>
          <Box>
            <Typography variant="subtitle2" gutterBottom>Needs attention</Typography>
            {problems.map((id) => {
              const s = status.get(id)!;
              return (
                <Link key={id} component="button" display="block" textAlign="left" color={colors[s.state].main} onClick={() => onPick(id)}>
                  {colors[s.state].icon} {shortName(id.slice(0, id.lastIndexOf(".")))}.{id.slice(id.lastIndexOf(".") + 1)}
                </Link>
              );
            })}
            {!problems.length && <Typography variant="body2" color="text.secondary">No problems in the last check.</Typography>}
            {never > 0 && <Typography variant="body2" color="text.secondary">{never} never checked.</Typography>}
          </Box>
          <Box>
            <Typography variant="subtitle2" gutterBottom>How to read</Typography>
            <Typography variant="body2" color="text.secondary">Arrows point from what is read to what uses it.</Typography>
            <Typography variant="body2" color="text.secondary">Click to highlight what is connected.</Typography>
            <Typography variant="body2" color="text.secondary">Double click to focus on it.</Typography>
            <Typography variant="body2" color="text.secondary">⌘/Ctrl+click to add to the focus.</Typography>
          </Box>
        </>
      )}
    </Stack>
  );
}
