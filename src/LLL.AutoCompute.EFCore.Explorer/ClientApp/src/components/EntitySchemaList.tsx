import { LinearProgress, Link, Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography } from "@mui/material";
import { useState } from "react";
import { useQuery } from "react-query";
import { NavLink } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel, EntModel } from "../models";
import { resultKey, useCheckStore } from "../results";
import { colors, shortName, states, statusOf } from "./checks";

export function EntitySchemaList() {
  const entsQuery = useQuery(["ents"], () => apiFetch<EntModel[]>(`/ents`));
  const computeds = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];
  const [filter, setFilter] = useState("");
  const { results } = useCheckStore();

  if (!entsQuery.data) return <LinearProgress />;

  // Entities with computeds first, those with problems on top
  const rows = entsQuery.data
    .filter((e) => e.name.toLowerCase().includes(filter.trim().toLowerCase()))
    .map((e) => {
      const own = computeds.filter((c) => c.entity === e.name);
      const found = own.map((c) => statusOf(results[resultKey(c.entity, c.member)]).state);
      const rank = !own.length ? 3 : found.includes("bad") ? 0 : found.includes("error") ? 1 : 2;
      return { name: e.name, count: own.length, found, rank };
    })
    .sort((a, b) => a.rank - b.rank || shortName(a.name).localeCompare(shortName(b.name)));

  return (
    <Stack padding={2} spacing={1.5}>
      <TextField size="small" label="Filter entities" autoFocus value={filter} onChange={(e) => setFilter(e.target.value)} sx={{ maxWidth: 420 }} />
      <TableContainer component={Paper}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>Entity</TableCell>
              <TableCell width={300}>Computeds</TableCell>
              <TableCell width={260}>Open</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.map((row) => {
              const base = `/${encodeURIComponent(row.name)}`;
              return (
                <TableRow key={row.name} hover>
                  <TableCell>
                    <Link component={NavLink} to={`${base}/schema`} fontWeight={600}>{shortName(row.name)}</Link>
                    <Typography variant="caption" color="text.secondary" sx={{ ml: 1 }}>{row.name}</Typography>
                  </TableCell>
                  <TableCell>
                    <Stack direction="row" spacing={1.5}>
                      {!row.count && <Typography variant="body2" color="text.disabled">—</Typography>}
                      {states.map((s) => {
                        const n = row.found.filter((x) => x === s).length;
                        return n ? (
                          <Typography key={s} variant="body2" fontWeight={600} color={colors[s].main} title={colors[s].label}>
                            {colors[s].icon} {n} {colors[s].label}
                          </Typography>
                        ) : null;
                      })}
                    </Stack>
                  </TableCell>
                  <TableCell>
                    <Stack direction="row" spacing={2}>
                      <Link component={NavLink} to={`${base}/schema`}>Schema</Link>
                      <Link component={NavLink} to={`${base}/items`}>Records</Link>
                      {row.count > 0 && <Link component={NavLink} to={`/?focus=${encodeURIComponent(row.name)}`}>Graph</Link>}
                    </Stack>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </TableContainer>
    </Stack>
  );
}
