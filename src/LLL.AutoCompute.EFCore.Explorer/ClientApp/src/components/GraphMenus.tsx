import { Checkbox, Popover, Button, FormControlLabel, Divider, Menu, MenuItem, Stack } from "@mui/material";
import VisibilityIcon from "@mui/icons-material/VisibilityOutlined";
import ArrowDropDownIcon from "@mui/icons-material/ArrowDropDown";
import DashboardIcon from "@mui/icons-material/DashboardOutlined";
import { useState } from "react";

// A button over the graph that opens its options
function GraphMenu({ label, icon, children }: { label: string; icon: React.ReactNode; children: React.ReactNode }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  return (
    <>
      <Button color="inherit" startIcon={icon} onClick={(e) => setAnchor(e.currentTarget)}
        sx={graphButton}>
        {label}
      </Button>
      <Popover open={!!anchor} anchorEl={anchor} onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "left" }}>
        <Stack p={2} width={240}>{children}</Stack>
      </Popover>
    </>
  );
}

const graphButton = { height: 36, textTransform: "none", px: 1.5, bgcolor: "#fff", border: "1px solid #ddd", "&:hover": { bgcolor: "#f5f5f5" } };

// How the nodes are grouped: the button says which way, the menu offers the others
function GroupSelect({ grouped, onGrouped, onReset }: { grouped: boolean; onGrouped: (value: boolean) => void; onReset?: () => void }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const choose = (action: () => void) => () => { setAnchor(null); action(); };

  return (
    <>
      <Button color="inherit" startIcon={<DashboardIcon />} endIcon={<ArrowDropDownIcon />} aria-haspopup="menu"
        onClick={(e) => setAnchor(e.currentTarget)} sx={graphButton}>
        Group by: {grouped ? "entity" : "none"}
      </Button>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)} PaperProps={{ sx: { minWidth: 200 } }}>
        <MenuItem selected={!grouped} onClick={choose(() => onGrouped(false))}>None</MenuItem>
        <MenuItem selected={grouped} onClick={choose(() => onGrouped(true))}>Entity</MenuItem>
        <Divider />
        <MenuItem disabled={!onReset} onClick={choose(() => onReset?.())}>Reset positions</MenuItem>
      </Menu>
    </>
  );
}

// How the graph is drawn: what appears in it, and how it is arranged
export function GraphMenus({ grouped, kinds, onGrouped, onKinds, onReset }: {
  grouped: boolean; kinds: string[]; onGrouped: (value: boolean) => void; onKinds: (kinds: string[]) => void; onReset?: () => void;
}) {
  const kind = (id: string, label: string) => (
    <FormControlLabel label={label} control={<Checkbox size="small" checked={kinds.includes(id)}
      onChange={(e) => onKinds(e.target.checked ? [...kinds, id] : kinds.filter((k) => k !== id))} />} />
  );

  return (
    <Stack direction="row" spacing={1}>
      <GraphMenu label="Show" icon={<VisibilityIcon />}>
        <FormControlLabel label="Computeds" control={<Checkbox size="small" checked disabled />} />
        {kind("properties", "Properties")}
        {kind("navigations", "Navigations")}
      </GraphMenu>
      <GroupSelect grouped={grouped} onGrouped={onGrouped} onReset={onReset} />
    </Stack>
  );
}
