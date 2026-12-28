import { DatePicker } from "@mui/x-date-pickers";
import { Button, Popover, Stack, Typography } from "@mui/material";
import DateRangeIcon from "@mui/icons-material/DateRange";
import { useState, useSyncExternalStore } from "react";

// One period for every consistency check, chosen in the header and remembered across visits
export interface Period {
  since: Date | null;
}

const storageKey = "autocompute:period";

function load(): Period {
  const stored = JSON.parse(localStorage.getItem(storageKey) ?? "null");
  if (stored) return { since: stored.since && new Date(stored.since) };
  const since = new Date();
  since.setMonth(since.getMonth() - 1);
  // A whole day, so that it is the same period after a reload
  since.setHours(0, 0, 0, 0);
  return { since };
}

let current = load();
const listeners = new Set<() => void>();

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => void listeners.delete(listener);
}

function update(next: Period) {
  current = next;
  localStorage.setItem(storageKey, JSON.stringify(next));
  listeners.forEach((listener) => listener());
}

export function usePeriod() {
  return [useSyncExternalStore(subscribe, () => current), update] as const;
}

export function toRange({ since }: Period) {
  return { since: since?.toISOString() };
}

const valid = (date: Date | null) => (date && !isNaN(date.getTime()) ? date : null);

function PeriodPicker({ period, onChange }: { period: Period; onChange: (period: Period) => void }) {
  return (
    <Stack direction="row" spacing={1}>
      <DatePicker label="Records from" value={period.since}
        onChange={(since) => onChange({ ...period, since: valid(since) })}
        slotProps={{ textField: { size: "small", sx: { width: 160 } } }} />
    </Stack>
  );
}

// The period in one button, for places too tight for the two fields
export function PeriodButton({ period, onChange }: { period: Period; onChange: (period: Period) => void }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const format = (date: Date) => date.toLocaleDateString([], { dateStyle: "medium" });

  return (
    <>
      <Button color="inherit" startIcon={<DateRangeIcon />} onClick={(e) => setAnchor(e.currentTarget)}
        sx={{ borderColor: "#ccc", textTransform: "none", height: 38, px: 1.5 }}>
        Check records: {period.since ? `since ${format(period.since)}` : "all"}
      </Button>
      <Popover open={!!anchor} anchorEl={anchor} onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "right" }} transformOrigin={{ vertical: "top", horizontal: "right" }}>
        <Stack p={2} spacing={2} width={390}>
          <Typography variant="subtitle2">Which records are checked</Typography>
          <Typography variant="body2" color="text.secondary">
            A consistency check only looks at records in this period, so it does not scan whole tables. It applies to every screen.
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Each entity decides which date counts, in its <code>ConsistencyFilter</code>. Entities without one are always checked
            in full.
          </Typography>
          <PeriodPicker period={period} onChange={onChange} />
        </Stack>
      </Popover>
    </>
  );
}
