import CloseIcon from "@mui/icons-material/Close";
import CenterFocusStrongIcon from "@mui/icons-material/CenterFocusStrong";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import DataObjectIcon from "@mui/icons-material/DataObject";
import TableRowsIcon from "@mui/icons-material/TableRows";
import ErrorOutlineIcon from "@mui/icons-material/ErrorOutline";
import { IconAction, LabelAction } from "./IconAction";
import { ExpressionView } from "./ExpressionView";
import { Box, Chip, Drawer, Stack, Typography } from "@mui/material";
import { useEffect, useRef, useState } from "react";
import { NavLink } from "react-router-dom";
import type { EntComputedModel, EntObserverModel } from "../models";
import { discardCheck, loadedOnly, pauseCheck, resultKey, runCheck, useCheckStore, type StoredResult } from "../results";
import { formatNumber } from "../utils";
import { Consistency } from "./Consistency";
import type { Period } from "./Period";

export type State = "bad" | "error" | "ok" | "unknown";
export interface Status { state: State; detail: string }

export const states: State[] = ["bad", "error", "ok", "unknown"];

export const colors: Record<State, { main: string; background: string; label: string; icon: string }> = {
  bad: { main: "#d32f2f", background: "#ffebee", label: "inconsistent", icon: "✖" },
  error: { main: "#ed6c02", background: "#fff3e0", label: "could not check", icon: "!" },
  ok: { main: "#2e7d32", background: "#f1f8f2", label: "consistent", icon: "✔" },
  unknown: { main: "#90a4ae", background: "#fff", label: "not checked", icon: "·" },
};

// Drops namespaces and outer classes, also inside generic arguments: A.Tag<A.Order> is Tag<Order>
export const shortName = (entity: string) => entity.replace(/(\w+[.+])+(?=\w)/g, "");

export function statusOf(result: StoredResult | undefined): Status {
  if (!result) return { state: "unknown", detail: "not checked" };
  if (result.error) return { state: "error", detail: "could not check" };
  // Nothing in the period means nothing is wrong in it
  if (result.checked === 0) return { state: "ok", detail: "no records" };
  return result.inconsistent > 0
    ? { state: "bad", detail: `${formatNumber(result.inconsistent, 0)} of ${formatNumber(result.checked, 0)} wrong` }
    : { state: "ok", detail: `${formatNumber(result.checked, 0)} ok` };
}

// Checks computeds one at a time, so the database is not hit by dozens of queries at once
export function useChecks(period: Period) {
  const { results } = useCheckStore();
  const [running, setRunning] = useState<{ done: number; total: number; current: EntComputedModel } | null>(null);
  const stopRef = useRef<() => void>(() => {});

  // Leaving the screen stops going through the list, there would be nothing left to stop it with
  useEffect(() => () => stopRef.current(), []);

  const check = async (targets: EntComputedModel[]) => {
    let stopped = false;
    for (let i = 0; i < targets.length && !stopped; i++) {
      const c = targets[i];
      const key = resultKey(c.entity, c.member);
      setRunning({ done: i, total: targets.length, current: c });
      stopRef.current = () => { stopped = true; pauseCheck(key); };
      const result = await runCheck(key, { entity: c.entity, member: c.member, since: period.since?.toISOString(), shared: true });
      // What was stopped halfway is not left around to be resumed
      if (result?.status === "paused") discardCheck(key);
    }
    setRunning(null);
  };

  return {
    results, running, check,
    stop: () => stopRef.current(),
    lastCheck: Math.max(0, ...Object.values(results).map((r) => r.at)),
  };
}

export function StateChips({ counts, value, onChange }: {
  counts: Record<State, number>; value: State | null; onChange: (value: State | null) => void;
}) {
  return (
    <>
      {states.filter((s) => counts[s] > 0 || value === s).map((s) => (
        <Chip key={s} label={`${colors[s].icon} ${counts[s]} ${colors[s].label}`} onClick={() => onChange(value === s ? null : s)}
          variant={value === s ? "filled" : "outlined"} title={`Show only the ${colors[s].label} ones`}
          sx={{ borderColor: colors[s].main, color: value === s ? "#fff" : colors[s].main, fontWeight: 600,
            "&.MuiChip-filled, &.MuiChip-filled:hover": { bgcolor: colors[s].main } }} />
      ))}
    </>
  );
}

// What a computed reads, apart by how far a change in it goes
function DrawerReads({ computed }: { computed: Pick<EntComputedModel, "dependencies" | "allEntitiesDependencies" | "loadedEntitiesDependencies"> }) {
  const loaded = loadedOnly(computed);
  const list = (title: string, hint: string, onlyLoaded: boolean) => {
    const reads = (computed.dependencies ?? []).filter((d) => loaded.has(resultKey(d.entityName, d.memberName)) === onlyLoaded);
    return reads.length > 0 && (
      <Box>
        <Typography variant="subtitle2">{title}</Typography>
        <Typography variant="caption" color="text.secondary" display="block" mb={0.5}>{hint}</Typography>
        <Stack direction="row" flexWrap="wrap" useFlexGap spacing={0.5}>
          {reads.map((d) => (
            <Chip key={resultKey(d.entityName, d.memberName)} size="small" variant="outlined" label={`${shortName(d.entityName)}.${d.memberName}`}
              sx={onlyLoaded ? { borderStyle: "dashed" } : undefined} />
          ))}
        </Stack>
      </Box>
    );
  };

  return (
    <>
      {list("Reads", "A change updates every affected record.", false)}
      {list("Reads, updating loaded records only", "A change to these updates just the records already loaded.", true)}
    </>
  );
}

// An observer has no stored value to check: what it watches and reads
export function ObserverDrawer({ observer, onClose }: { observer: EntObserverModel | null; onClose: () => void }) {
  return (
    <Drawer anchor="right" open={!!observer} onClose={onClose}>
      {observer && (
        <Stack width={560} p={2.5} spacing={2}>
          <Stack direction="row" justifyContent="space-between" alignItems="flex-start">
            <Box>
              <Typography variant="caption" color="text.secondary">{observer.entity}</Typography>
              <Typography variant="h6">{observer.name}</Typography>
            </Box>
            <IconAction title="Close" onClick={onClose}><CloseIcon /></IconAction>
          </Stack>
          <ExpressionView expression={observer.expression} title={`${shortName(observer.entity)}.${observer.name}`} />
          <DrawerReads computed={observer} />
        </Stack>
      )}
    </Drawer>
  );
}

// Details of a computed. Docked, it sits beside the content instead of covering it
export function ComputedDrawer({ computed, period, onClose, docked, onIsolate, record }: {
  computed: EntComputedModel | null;
  period: Period;
  onClose: () => void;
  docked?: boolean;
  onIsolate?: () => void;
  // What is said of one record, when the computed was opened from it
  record?: React.ReactNode;
}) {
  const content = computed && (
        <Stack width={docked ? undefined : 560} p={2.5} spacing={2}>
          <Stack direction="row" justifyContent="space-between" alignItems="flex-start">
            <Box>
              <Typography variant="caption" color="text.secondary">{computed.entity}</Typography>
              <Typography variant="h6">{computed.member}</Typography>
            </Box>
            <IconAction title="Close" onClick={onClose}><CloseIcon /></IconAction>
          </Stack>
          {record}
          <Stack direction="row" columnGap={0.5} flexWrap="wrap">
            {onIsolate && <LabelAction title="Focus on this" startIcon={<CenterFocusStrongIcon />} onClick={onIsolate}>Focus</LabelAction>}
            {!docked && (
              <LabelAction title="Show what is connected to this in the graph" startIcon={<AccountTreeIcon />} component={NavLink}
                to={`/?focus=${encodeURIComponent(resultKey(computed.entity, computed.member))}`}>Graph</LabelAction>
            )}
            <LabelAction title="The entity's properties and relationships" startIcon={<DataObjectIcon />} component={NavLink} to={`/${encodeURIComponent(computed.entity)}/schema#${computed.member}`}>Schema</LabelAction>
            <LabelAction title="The entity's records, with this value" startIcon={<TableRowsIcon />} component={NavLink}
              to={`/${encodeURIComponent(computed.entity)}/items?include=Id,ToString(),${computed.member}`}>Records</LabelAction>
            <LabelAction title="The records where the stored value is wrong" startIcon={<ErrorOutlineIcon />} component={NavLink}
              to={`/${encodeURIComponent(computed.entity)}/items?include=Id,ToString()&inconsistentMember=${computed.member}${period.since ? `&since=${period.since.toISOString().slice(0, 10)}` : ""}`}>Inconsistent</LabelAction>
          </Stack>
          {record && <Typography variant="subtitle2">All records</Typography>}
          <Consistency key={resultKey(computed.entity, computed.member)} entityName={computed.entity} memberName={computed.member} period={period} />
          <ExpressionView computed={computed} title={`${shortName(computed.entity)}.${computed.member}`} />
          <DrawerReads computed={computed} />
        </Stack>
  );

  if (docked) {
    return content ? <Box sx={{ flexGrow: 1, minHeight: 0, overflowY: "auto", border: "1px solid #ddd", borderRadius: 2 }}>{content}</Box> : null;
  }
  return <Drawer anchor="right" open={!!computed} onClose={onClose}>{content}</Drawer>;
}
