import { Box, Breadcrumbs, Button, Link, Stack, Tab, Tabs, Typography } from "@mui/material";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import { NavLink } from "react-router-dom";
import { shortName } from "./checks";

// The same top for the schema, the records and one record of an entity
export function EntityHeader({ entity, view, record, actions, explorer }: {
  entity: string;
  view: "schema" | "items";
  record?: string;
  actions?: React.ReactNode;
  // Where the data explorer shows what this page shows
  explorer?: string;
}) {
  const base = `/${encodeURIComponent(entity)}`;
  // Data goes to the data explorer; the schema, to the graph of computeds
  const [target, label] = view === "schema"
    ? [`/?focus=${encodeURIComponent(entity)}`, "Show in computeds graph"]
    : [explorer ?? `/records?add=${encodeURIComponent(record ? `${entity}#${record}` : `all:${entity}`)}`, "Open in data explorer"];
  const open = <Button component={NavLink} to={target} startIcon={<AccountTreeIcon />}>{label}</Button>;

  return (
    <Stack spacing={1}>
      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        {/* The path is the title */}
        <Breadcrumbs sx={{ "& ol": { alignItems: "baseline" }, "& a": { fontSize: 14 }, "& h1": { fontSize: 22, lineHeight: 1.4 } }}>
          <Link component={NavLink} to="/entities" color="text.secondary" underline="hover">Entities</Link>
          {record
            ? <Link component={NavLink} to={`${base}/items`} color="text.secondary" underline="hover" title={entity}>{shortName(entity)}</Link>
            : <Typography variant="h6" component="h1" fontWeight="bold" color="text.primary" title={entity}>{shortName(entity)}</Typography>}
          {record && <Typography variant="h6" component="h1" fontWeight="bold" color="text.primary">#{record}</Typography>}
        </Breadcrumbs>
        <Box flexGrow={1} />
        {/* One record has no tabs, so its actions stay up here */}
        {record && <>{actions}{open}</>}
      </Stack>
      {!record && (
        // What acts on the records sits beside the tab that shows them
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap
          sx={{ borderBottom: 1, borderColor: "divider", pb: 0.5, "& .MuiButton-root": { py: 0.25 } }}>
          <Tabs value={view} sx={{ minHeight: 36, mb: -0.5, "& .MuiTab-root": { minHeight: 36, py: 0.5 } }}>
            <Tab label="Schema" value="schema" component={NavLink} to={`${base}/schema`} />
            <Tab label="Records" value="items" component={NavLink} to={`${base}/items`} />
          </Tabs>
          <Box flexGrow={1} />
          {actions}
          {open}
        </Stack>
      )}
    </Stack>
  );
}
