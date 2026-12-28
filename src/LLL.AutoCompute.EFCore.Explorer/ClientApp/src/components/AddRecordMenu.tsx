import { Autocomplete, Button, Checkbox, FormControlLabel, Popover, Stack, TextField, ToggleButton, ToggleButtonGroup } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useState } from "react";
import { shortName } from "./checks";
import { open } from "./recordsCanvas";

// The buttons over the graph look alike
export const TOOL = {
  height: 36, textTransform: "none", px: 1.5, bgcolor: "#fff", border: "1px solid #ddd", "&:hover": { bgcolor: "#f5f5f5" },
  "&.Mui-disabled": { bgcolor: "#fff" },
} as const;

// Puts a record, or every record of an entity, on the canvas
export function AddMenu({ entities, computed, onRecord, onList }: {
  entities: string[]; computed: Set<string>; onRecord: (entity: string, key: string) => void; onList: (entity: string, onlyInconsistent: boolean) => void;
}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [kind, setKind] = useState<"record" | "list">("record");
  const [entity, setEntity] = useState<string | null>(null);
  const [key, setKey] = useState("");
  const [onlyInconsistent, setOnlyInconsistent] = useState(false);
  // Without computeds there is nothing to be inconsistent
  const canFilter = !!entity && computed.has(entity);

  const add = (put: () => void) => {
    put();
    setKey("");
    setOnlyInconsistent(false);
    setAnchor(null);
  };
  const ready = !!entity && (kind === "list" || !!key.trim());
  const submit = () => ready && add(() => (kind === "list" ? onList(entity, canFilter && onlyInconsistent) : onRecord(entity, key.trim())));

  return (
    <>
      <Button color="inherit" startIcon={<AddIcon />} onClick={(e) => setAnchor(e.currentTarget)} sx={TOOL}>Add</Button>
      <Popover open={!!anchor} anchorEl={anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: "bottom", horizontal: "left" }}>
        <Stack p={2} spacing={1.5} width={320}>
          <ToggleButtonGroup size="small" exclusive fullWidth value={kind} onChange={(_, v) => v && setKind(v)}>
            <ToggleButton value="record">Record</ToggleButton>
            <ToggleButton value="list">List</ToggleButton>
          </ToggleButtonGroup>
          <Autocomplete size="small" options={[...entities].sort((a, b) => shortName(a).localeCompare(shortName(b)))}
            getOptionLabel={shortName} value={entity} onChange={(_, v) => setEntity(v)}
            renderInput={(props) => <TextField {...props} label="Entity" autoFocus />} />
          {kind === "record" && (
            <TextField size="small" label="Id" value={key}
              onChange={(e) => setKey(e.target.value)} onKeyDown={(e) => {
                if (e.key !== "Enter") return;
                // Or it reaches the button that gets the focus back, and opens the menu again
                e.preventDefault();
                submit();
              }} />
          )}
          {kind === "list" && canFilter && (
            <FormControlLabel label="Only inconsistent"
              control={<Checkbox size="small" checked={onlyInconsistent} onChange={(_, v) => setOnlyInconsistent(v)} />} />
          )}
          <Button variant="contained" onClick={submit} disabled={!ready}>Add</Button>
        </Stack>
      </Popover>
    </>
  );
}
