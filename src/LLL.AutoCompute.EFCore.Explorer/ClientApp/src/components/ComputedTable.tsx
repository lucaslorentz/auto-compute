import {
  Box, IconButton, Link, Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, Tooltip, Typography,
} from "@mui/material";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import { Fragment, useState } from "react";
import { useQuery } from "react-query";
import { NavLink } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel, EntObservedMemberModel, EntObserverModel } from "../models";
import { loadedOnly, resultKey, type StoredResult } from "../results";
import { colors, ObserverDrawer, shortName, states, statusOf, type Status } from "./checks";

const MAX_READS = 6;

// What a computed reads; other computeds are coloured by where they stand
export function Reads({ reads, statuses, loaded }: { reads: EntObservedMemberModel[]; statuses: Map<string, Status>; loaded: Set<string> }) {
  const [all, setAll] = useState(false);
  // Computeds first, since they are the ones that carry a problem forward
  const sorted = [...reads].sort((a, b) =>
    Number(statuses.has(resultKey(b.entityName, b.memberName))) - Number(statuses.has(resultKey(a.entityName, a.memberName))));
  return (
    <Stack direction="row" flexWrap="wrap" useFlexGap spacing={0.5} alignItems="center">
      {(all ? sorted : sorted.slice(0, MAX_READS)).map((d) => {
        const key = resultKey(d.entityName, d.memberName);
        const status = statuses.get(key);
        return (
          <Box key={key} title={`${d.entityName}.${d.memberName}${loaded.has(key) ? "\nA change only updates records already loaded" : ""}`} sx={{
            px: 0.75, borderRadius: 1, fontSize: 12, lineHeight: "20px", border: "1px solid", borderStyle: loaded.has(key) ? "dashed" : "solid",
            borderColor: status ? colors[status.state].main : "#cfd8dc",
            bgcolor: status ? colors[status.state].background : "transparent",
          }}>
            <Box component="span" color="text.secondary">{shortName(d.entityName)}.</Box>{d.memberName}
          </Box>
        );
      })}
      {sorted.length > MAX_READS && (
        <Link component="button" variant="caption" onClick={(e: React.MouseEvent) => { e.stopPropagation(); setAll(!all); }}>
          {all ? "less" : `+${sorted.length - MAX_READS} more`}
        </Link>
      )}
    </Stack>
  );
}

// The computeds the graph would draw, as rows with their last check, plus the observers
export function ComputedTable({ computeds, results, running, picked, onPick, onCheck }: {
  computeds: EntComputedModel[];
  results: Record<string, StoredResult>;
  running: EntComputedModel | null;
  picked: string | null;
  onPick: (id: string) => void;
  onCheck: (computed: EntComputedModel) => void;
}) {
  const [observer, setObserver] = useState<EntObserverModel | null>(null);
  const all = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];
  const observers = useQuery(["observers"], () => apiFetch<EntObserverModel[]>(`/observers`)).data ?? [];

  const statuses = new Map(all.map((c) => {
    const key = resultKey(c.entity, c.member);
    return [key, statusOf(results[key])];
  }));
  const statusFor = (c: EntComputedModel) => statusOf(results[resultKey(c.entity, c.member)]);

  // Entities with problems come first
  const rank = (c: EntComputedModel) => states.indexOf(statusFor(c).state === "unknown" ? "ok" : statusFor(c).state);
  const groups = [...new Set(computeds.map((c) => c.entity))]
    .map((entity) => {
      const members = computeds.filter((c) => c.entity === entity).sort((a, b) => rank(a) - rank(b) || a.member.localeCompare(b.member));
      return { entity, members, rank: rank(members[0]) };
    })
    .sort((a, b) => a.rank - b.rank || shortName(a.entity).localeCompare(shortName(b.entity)));

  return (
    <Stack spacing={1.5} p={1.5}>
      <TableContainer component={Paper} variant="outlined">
        <Table size="small">
          <TableHead sx={{ bgcolor: "action.hover" }}>
            <TableRow>
              <TableCell width={260} sx={{ fontWeight: "bold" }}>Computed</TableCell>
              <TableCell width={230} sx={{ fontWeight: "bold" }}>Consistency</TableCell>
              <TableCell sx={{ fontWeight: "bold" }}>Reads</TableCell>
              <TableCell width={130} align="right" sx={{ fontWeight: "bold" }}>Actions</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {groups.map((group) => (
              <Fragment key={group.entity}>
                <TableRow sx={{ bgcolor: "#fafafa" }}>
                  <TableCell colSpan={4} sx={{ fontWeight: 700 }}>
                    <Link component={NavLink} to={`/${encodeURIComponent(group.entity)}/schema`} underline="hover" title={group.entity}>
                      {shortName(group.entity)}
                    </Link>
                  </TableCell>
                </TableRow>
                {group.members.map((c) => {
                  const status = statusFor(c);
                  const result = results[resultKey(c.entity, c.member)];
                  const busy = running === c;
                  return (
                    <TableRow key={c.member} hover selected={picked === resultKey(c.entity, c.member)} sx={{ cursor: "pointer" }}
                      onClick={() => onPick(resultKey(c.entity, c.member))}>
                      <TableCell sx={{ pl: 4, fontWeight: 500, borderLeft: `4px solid ${colors[status.state].main}` }}>{c.member}</TableCell>
                      <TableCell>
                        <Typography variant="body2" color={colors[status.state].main} fontWeight={600}>
                          {colors[status.state].icon} {busy ? "checking…" : status.detail}
                        </Typography>
                        {result && (
                          <Typography variant="caption" color="text.secondary" display="block" whiteSpace="nowrap">
                            {result.since && <>records since {new Date(result.since).toLocaleDateString()}<br /></>}
                            checked {new Date(result.at).toLocaleString([], { dateStyle: "short", timeStyle: "short" })}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell><Reads reads={c.dependencies ?? []} statuses={statuses} loaded={loadedOnly(c)} /></TableCell>
                      <TableCell align="right" sx={{ whiteSpace: "nowrap" }} onClick={(e) => e.stopPropagation()}>
                        <Tooltip arrow title="Check this one">
                          <span>
                            <IconButton size="small" disabled={!!running} onClick={() => onCheck(c)}>
                              <PlayArrowIcon sx={{ fontSize: 18 }} />
                            </IconButton>
                          </span>
                        </Tooltip>
                      </TableCell>
                    </TableRow>
                  );
                })}
              </Fragment>
            ))}
            {!groups.length && (
              <TableRow><TableCell colSpan={4} align="center">Nothing matches the filter.</TableCell></TableRow>
            )}
          </TableBody>
        </Table>
      </TableContainer>

      {observers.length > 0 && (
        <>
        <Typography variant="h6">Observers</Typography>
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead sx={{ bgcolor: "action.hover" }}>
              <TableRow>
                <TableCell width={260} sx={{ fontWeight: "bold" }}>Observer</TableCell>
                <TableCell width={230} sx={{ fontWeight: "bold" }}>Entity</TableCell>
                <TableCell sx={{ fontWeight: "bold" }}>Reads</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {observers.map((o) => (
                <TableRow key={`${o.entity}.${o.name}`} hover sx={{ cursor: "pointer" }} onClick={() => setObserver(o)}>
                  <TableCell sx={{ fontWeight: 500 }}>{o.name}</TableCell>
                  <TableCell>
                    <Link component={NavLink} to={`/${encodeURIComponent(o.entity)}/schema#${encodeURIComponent(o.name)}`} underline="hover" title={o.entity}
                      onClick={(e: React.MouseEvent) => e.stopPropagation()}>
                      {shortName(o.entity)}
                    </Link>
                  </TableCell>
                  <TableCell><Reads reads={o.dependencies ?? []} statuses={statuses} loaded={loadedOnly(o)} /></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
        <ObserverDrawer observer={observer} onClose={() => setObserver(null)} />
        </>
      )}
    </Stack>
  );
}
