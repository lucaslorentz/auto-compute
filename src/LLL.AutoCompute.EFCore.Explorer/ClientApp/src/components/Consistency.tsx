import { toRange, type Period } from "./Period";
import { DatePicker } from "@mui/x-date-pickers";
import {
  Stack, Typography, CircularProgress, IconButton, Box, Tooltip, LinearProgress, Button,
} from "@mui/material";
import AutoFixNormalIcon from "@mui/icons-material/AutoFixNormal";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import PauseIcon from "@mui/icons-material/Pause";
import StopIcon from "@mui/icons-material/Stop";
import RefreshIcon from "@mui/icons-material/Refresh";
import { CheckCircle, Warning } from "@mui/icons-material";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { apiPost } from "../api";
import type { ConsistencyFixPageModel } from "../models";
import { formatNumber } from "../utils";
import { checkOf, discardCheck, PAGE_SIZE, pauseCheck, resultKey, runCheck, useCheckStore } from "../results";

export function Consistency({
  entityName,
  memberName,
  period,
}: {
  entityName: string;
  memberName: string;
  period: Period;
}) {
  // The page's period applies unless this computed was given its own
  const [override, setOverride] = useState<Period | null>(null);
  const { since } = override ?? period;
  const [fixing, setFixing] = useState(false);
  const navigate = useNavigate();

  const key = resultKey(entityName, memberName);
  const base = `/ents/${entityName}/members/${memberName}/consistency`;
  const rangeBody = toRange({ since });
  // Nothing is checked until asked for, but the last check of the same period is shown again
  const run = checkOf(useCheckStore(), key, since?.toISOString());

  const check = (resume?: boolean) => void runCheck(key,
    { entity: entityName, member: memberName, since: since?.toISOString(), shared: !override, resume });
  const start = () => check();

  const percentage = run && run.checked > 0 ? (100 * (run.checked - run.inconsistent)) / run.checked : 100;
  const isHealthy = run?.status === "done" && run.inconsistent === 0;
  const handleNavigateToInconsistent = () => {
    const parts = [`include=Id,ToString()`, `inconsistentMember=${memberName}`];
    if (since) parts.push(`since=${since.toISOString().slice(0, 10)}`);
    navigate({ pathname: `/${entityName}/items`, search: `?${parts.join("&")}` });
  };

  const showBar = run?.status === "running" || run?.status === "paused";

  return (
    <Stack spacing={0.5}>
      <Stack direction="row" spacing={1} alignItems="center">
        {/* Shows the page's period, greyed, until this computed is given its own */}
        <DatePicker label="Records from" value={override ? override.since : period.since} disabled={fixing}
          onChange={(date) => {
            if (!date) setOverride(null);
            else if (!isNaN(date.getTime())) setOverride({ since: date });
          }}
          slotProps={{
            field: { clearable: !!override, onClear: () => setOverride(null) },
            textField: {
              size: "small",
              title: override ? "Used only for this computed" : "The page's period. Change it to use another one only here",
              sx: {
                width: 160,
                "& .MuiInputBase-root": { height: 32, pr: 1.5 },
                "& .MuiIconButton-root": { p: 0.25 },
                ...(!override && { "& .MuiInputBase-input": { color: "text.secondary" } }),
              },
            },
          }} />

        <Box sx={{ flexGrow: 1, position: "relative" }}>
          {!run ? (
            <Tooltip arrow title="Compare the stored values with the computed ones in the period. Changes nothing.">
              <span><Button size="small" variant="outlined" startIcon={<PlayArrowIcon />} onClick={start} sx={{ textTransform: "none", height: 32 }}>
                Check records
              </Button></span>
            </Tooltip>
          ) : (
            <Stack direction="row" alignItems="center" spacing={0.5}>
              <Tooltip
                title={run.status !== "done" ? "Checking…" : isHealthy
                  ? "All records are consistent"
                  : `${formatNumber(run.inconsistent, 0)} inconsistent records — click to view`}
                arrow
              >
                <Box
                  onClick={run.status === "done" && !isHealthy ? handleNavigateToInconsistent : undefined}
                  sx={{
                    py: 0.75, px: 1.5, borderRadius: 2, flexGrow: 0,
                    bgcolor: run.status === "error" ? "error.dark"
                      : run.status !== "done" ? (run.inconsistent > 0 ? "warning.main" : "info.main")
                      : isHealthy ? "success.main" : "error.main",
                    display: "flex", alignItems: "center", gap: 0.75,
                    ...(run.status === "done" && !isHealthy && { cursor: "pointer", "&:hover": { opacity: 0.85 } }),
                  }}
                >
                  {run.status === "running" ? <CircularProgress size={20} sx={{ color: "white" }} />
                    : isHealthy ? <CheckCircle sx={{ fontSize: 22, color: "white" }} />
                    : <Warning sx={{ fontSize: 22, color: "white" }} />}
                  <Typography variant="caption" sx={{ fontWeight: "bold", color: "white", fontSize: "0.8rem", whiteSpace: "nowrap" }}>
                    {formatNumber(percentage, 2)}%
                  </Typography>
                </Box>
              </Tooltip>

              {run.status === "running" && (
                <Tooltip arrow title="Pause the check">
                  <span><IconButton size="small" onClick={() => pauseCheck(key)}>
                    <PauseIcon sx={{ fontSize: 18 }} />
                  </IconButton></span>
                </Tooltip>
              )}
              {(run.status === "paused" || run.status === "error") && (
                <Tooltip arrow title="Resume the check where it stopped">
                  <span><IconButton size="small" onClick={() => check(true)}>
                    <PlayArrowIcon sx={{ fontSize: 18 }} />
                  </IconButton></span>
                </Tooltip>
              )}
              {showBar && (
                <Tooltip arrow title="Cancel and discard this check">
                  <span><IconButton size="small" onClick={() => discardCheck(key)}>
                    <StopIcon sx={{ fontSize: 18 }} />
                  </IconButton></span>
                </Tooltip>
              )}
              {(run.status === "done" || run.status === "error") && (
                <Tooltip arrow title="Check again">
                  <span><IconButton size="small" onClick={start} disabled={fixing}>
                    <RefreshIcon sx={{ fontSize: 16 }} />
                  </IconButton></span>
                </Tooltip>
              )}
            </Stack>
          )}
        </Box>
      </Stack>

      {run?.status === "running" && <LinearProgress sx={{ height: 6, borderRadius: 3 }} />}
      {run && (
        <Typography variant="caption" color="text.secondary" sx={{ fontSize: "0.7rem" }}>
          {formatNumber(run.checked, 0)} checked
          {" · "}
          <Box component="span" sx={{ color: run.inconsistent > 0 ? "error.main" : "success.main", fontWeight: 600 }}>
            {formatNumber(run.inconsistent, 0)} inconsistent
          </Box>
          {run.status === "paused" ? " · paused" : ""}
          {run.status === "done" && run.at ? ` · ${new Date(run.at).toLocaleString()}` : ""}
        </Typography>
      )}
      {run?.status === "error" && <Typography variant="caption" color="error">{run.error}</Typography>}

      {run && run.inconsistent > 0 && run.status !== "running" && (
        // Another period is another set of records, so it starts over
        <Fix key={`${base} ${since?.getTime()}`} base={base} rangeBody={rangeBody}
          // A check that stopped halfway does not know how many there are
          expected={run.status === "done" ? run.inconsistent : undefined}
          onBusy={setFixing} onDone={start} />
      )}
    </Stack>
  );
}

// Recalculates and saves the wrong records, a batch at a time
function Fix({
  base, rangeBody, expected, onBusy, onDone,
}: {
  base: string;
  rangeBody: { since?: string };
  expected?: number;
  onBusy: (busy: boolean) => void;
  onDone: () => void;
}) {
  const [status, setStatus] = useState<"idle" | "running" | "paused" | "error">("idle");
  const [fixed, setFixed] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const pageTokenRef = useRef<string | null>(null);
  const stopRef = useRef(false);

  // Nor keep saving once the button is gone
  useEffect(() => () => { stopRef.current = true; onBusy(false); }, [onBusy]);

  const runFix = async () => {
    stopRef.current = false;
    setStatus("running");
    setError(null);
    onBusy(true);
    try {
      while (!stopRef.current) {
        const page = await apiPost<ConsistencyFixPageModel>(`${base}/fix-page`, {
          body: JSON.stringify({ ...rangeBody, pageToken: pageTokenRef.current, pageSize: PAGE_SIZE }),
        });
        setFixed((f) => f + page.fixedCount);
        pageTokenRef.current = page.nextPageToken;
        if (!page.nextPageToken) {
          onBusy(false);
          onDone();
          return;
        }
      }
      setStatus("paused");
    } catch (e) {
      setError((e as Error).message);
      setStatus("error");
    }
    onBusy(false);
  };

  const label = status !== "idle" ? "Resume fixing"
    : expected === undefined ? "Fix inconsistencies"
    : `Fix ${formatNumber(expected, 0)} ${expected === 1 ? "record" : "records"}`;

  return (
    <Stack spacing={0.5} sx={{ pt: 0.5 }}>
      {status === "running" ? (
        <Button variant="outlined" size="small" startIcon={<PauseIcon />} onClick={() => { stopRef.current = true; }}
          sx={{ textTransform: "none" }}>
          Pause fixing
        </Button>
      ) : (
        <Button variant="contained" size="small" startIcon={<AutoFixNormalIcon />} onClick={runFix}
          title="Recalculate these records and save them" sx={{ textTransform: "none", fontWeight: 700 }}>
          {label}
        </Button>
      )}
      {status !== "idle" && (
        <>
          <LinearProgress variant={expected || status !== "running" ? "determinate" : "indeterminate"}
            value={expected ? Math.min(100, (fixed / expected) * 100) : 0} sx={{ height: 6, borderRadius: 3 }} />
          <Typography variant="caption" color="text.secondary">
            {formatNumber(fixed, 0)} fixed{expected ? ` of about ${formatNumber(expected, 0)}` : ""}
          </Typography>
        </>
      )}
      {error && <Typography variant="caption" color="error">{error}</Typography>}
    </Stack>
  );
}
