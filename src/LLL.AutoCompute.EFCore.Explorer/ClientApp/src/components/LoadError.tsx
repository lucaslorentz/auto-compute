import { Alert, Button, Stack } from "@mui/material";
import { NavLink } from "react-router-dom";

export function LoadError({ what, error }: { what: string; error: unknown }) {
  return (
    <Stack padding={2} spacing={2} alignItems="flex-start">
      <Alert severity="error">Could not load {what}: {(error as Error).message}</Alert>
      <Button component={NavLink} to="/entities">Back to entities</Button>
    </Stack>
  );
}
