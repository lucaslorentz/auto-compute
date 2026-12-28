import { AppBar, Autocomplete, Box, Tab, Tabs, TextField, Toolbar, Typography } from "@mui/material";
import { useQuery } from "react-query";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel, EntModel } from "../models";
import { resultKey } from "../results";
import { shortName } from "./checks";
import { PeriodButton, usePeriod } from "./Period";

export const BAR_HEIGHT = 52;

// Jumps to any entity or computed from anywhere
function Search() {
  const navigate = useNavigate();
  const ents = useQuery(["ents"], () => apiFetch<EntModel[]>(`/ents`)).data ?? [];
  const computeds = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];
  const options = [
    ...computeds.map((c) => ({
      group: "Computeds", label: `${shortName(c.entity)}.${c.member}`,
      to: `/?focus=${encodeURIComponent(resultKey(c.entity, c.member))}`,
    })),
    ...ents.map((e) => ({ group: "Entities", label: shortName(e.name), to: `/${encodeURIComponent(e.name)}/schema` })),
  ].sort((a, b) => a.group.localeCompare(b.group) || a.label.localeCompare(b.label));

  return (
    <Autocomplete size="small" sx={{ width: 280 }} options={options} groupBy={(o) => o.group} value={null}
      blurOnSelect clearOnBlur onChange={(_, o) => o && navigate(o.to)}
      renderOption={(props, o) => <li {...props} key={o.to}>{o.label}</li>}
      renderInput={(props) => <TextField {...props} placeholder="Go to an entity or computed…" />} />
  );
}

// Each tab goes back to where it was left, filters and all
const lastInTab: Record<string, string> = {};

export function AppShell({ children }: { children: React.ReactNode }) {
  const { pathname, search } = useLocation();
  const [period, setPeriod] = usePeriod();
  const tab = pathname === "/" || pathname === "/records" ? pathname : "/entities";

  lastInTab[tab] = pathname + search;
  const to = (value: string) => (value === tab ? value : lastInTab[value] ?? value);

  return (
    <Box>
      <AppBar position="sticky" color="default" elevation={0} sx={{ borderBottom: "1px solid #ddd", bgcolor: "#fff" }}>
        <Toolbar variant="dense" sx={{ minHeight: BAR_HEIGHT - 1, gap: 3 }}>
          <Typography variant="h6" fontWeight={700} noWrap>AutoCompute</Typography>
          <Tabs value={tab} sx={{ minHeight: BAR_HEIGHT - 1, "& .MuiTab-root": { minHeight: BAR_HEIGHT - 1 } }}>
            <Tab label="Computeds" value="/" component={Link} to={to("/")} />
            <Tab label="Entities" value="/entities" component={Link} to={to("/entities")} />
            <Tab label="Data explorer" value="/records" component={Link} to={to("/records")} />
          </Tabs>
          <Box flexGrow={1} />
          <PeriodButton period={period} onChange={setPeriod} />
          <Search />
        </Toolbar>
      </AppBar>
      {children}
    </Box>
  );
}
