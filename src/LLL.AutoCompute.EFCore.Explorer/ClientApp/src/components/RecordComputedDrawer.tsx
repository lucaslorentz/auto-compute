import { Button, Stack, Typography } from "@mui/material";
import React from "react";
import { useMutation, useQuery, useQueryClient } from "react-query";
import { apiFetch, apiPost } from "../api";
import type { EntComputedModel } from "../models";
import { ComputedDrawer } from "./checks";
import { usePeriod } from "./Period";
import type { ComputedValue } from "./recordData";

// The details of a computed, as seen from one record: what it has saved, what it should have and how to fix it
export function RecordComputedDrawer({ record, value, onClose, docked }: {
  record: { entity: string; key: string };
  value: ComputedValue | undefined;
  onClose: () => void;
  docked?: boolean;
}) {
  const computeds = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];
  const [period] = usePeriod();
  const queryClient = useQueryClient();
  const fix = useMutation({
    mutationFn: (memberName: string) =>
      apiPost(`/ents/${record.entity}/items/${encodeURIComponent(record.key)}/fix`, { memberName }),
    onSuccess: () => queryClient.invalidateQueries(["ents"]),
  });

  const computed = (value && computeds.find((c) => c.entity === record.entity && c.member === value.member)) ?? null;

  return (
    <ComputedDrawer computed={computed} period={period} onClose={onClose} docked={docked} record={value && (
      <Stack spacing={0.5} alignItems="flex-start">
        <Typography variant="subtitle2">Record #{record.key}</Typography>
        {value.error ? (
          <Typography variant="body2" color="warning.main">{value.error}</Typography>
        ) : (
          <>
            <Typography variant="body2">Saved: {value.stored ?? "—"}</Typography>
            <Typography variant="body2" color={value.consistent ? "text.secondary" : "error"}>
              {value.consistent ? "Matches the computed value" : `Should be: ${value.expected ?? "—"}`}
            </Typography>
          </>
        )}
        {!value.consistent && !value.error && (
          <Button size="small" variant="outlined" color="error" disabled={fix.isLoading} onClick={() => fix.mutate(value.member)}>
            Fix this record
          </Button>
        )}
        {fix.isError && <Typography variant="body2" color="error">{String(fix.error)}</Typography>}
      </Stack>
    )} />
  );
}
