import AutoFixNormalIcon from "@mui/icons-material/AutoFixNormal";
import {
  Button,
  Chip,
  LinearProgress,
  Link,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from "@mui/material";
import React from "react";
import { useMutation, useQuery, useQueryClient } from "react-query";
import { NavLink, useParams } from "react-router-dom";
import { apiFetch, apiPost } from "../api";
import type { EntDataModel, EntDetailsModel } from "../models";
import { NavigationRenderer } from "./NavigationRenderer";
import { ValueRenderer } from "./ValueRenderer";
import { EntityHeader } from "./EntityHeader";
import { LoadError } from "./LoadError";
import { shortName } from "./checks";

export function EntityItemDetails() {
  const { name, id } = useParams();

  const entSchemaQuery = useQuery(["ents", name], () => apiFetch<EntDetailsModel>(`/ents/${name}`), { enabled: !!name });
  const entDataQuery = useQuery(["ents", name, "items", id], () => apiFetch<EntDataModel>(`/ents/${name}/items/${id}`), { enabled: !!name && !!id, retry: false });

  const queryClient = useQueryClient();
  const fixMutation = useMutation({
    mutationFn: async ({ memberName }: { memberName?: string }) => {
      await apiPost(`/ents/${name}/items/${id}/fix${memberName ? `?memberName=${memberName}` : ""}`);
    },
    onSuccess: () => {
      queryClient.invalidateQueries(["ents", name, "items", id]);
    },
  });

  const entSchema = entSchemaQuery.data;
  const entData = entDataQuery.data;

  const error = entSchemaQuery.error ?? entDataQuery.error;
  if (error) return <LoadError what={`${name} #${id}`} error={error} />;
  if (!entSchema || !entData) return <LinearProgress />;

  const computedProperties = entSchema.properties.filter((p) => p.computed);
  const wrong = computedProperties.filter((p) => entData.membersConsistency[p.name] !== true);
  const hasInconsistencies = Object.values(entData.membersConsistency).some((v) => v !== true);
  const properties = entSchema.properties.filter((p) => !p.computed);

  return (
    <Stack padding={2} spacing={2}>
      <EntityHeader entity={entSchema.name} view="items" record={String(entData.id)} actions={
        hasInconsistencies ? (
          <Button color="error" variant="contained" startIcon={<AutoFixNormalIcon />}
            onClick={() => fixMutation.mutate({})} disabled={fixMutation.isLoading}>
            Fix all
          </Button>
        ) : undefined
      } />

      {computedProperties.length > 0 && (
        <Stack spacing={0.5}>
          <Typography variant="h6">
            Computeds{" "}
            <Typography component="span" fontWeight={600} color={wrong.length ? "error.main" : "success.main"}>
              {wrong.length ? `✖ ${wrong.length} inconsistent` : "✔ all consistent"}
            </Typography>
          </Typography>
          <TableContainer component={Paper}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell width={300}>Name</TableCell>
                  <TableCell>Stored</TableCell>
                  <TableCell>Computed now</TableCell>
                  <TableCell width={110} />
                </TableRow>
              </TableHead>
              <TableBody>
                {[...wrong, ...computedProperties.filter((p) => !wrong.includes(p))].map((property) => {
                  const isWrong = wrong.includes(property);
                  return (
                    <TableRow key={property.name} hover>
                      <TableCell sx={{ fontWeight: 600, borderLeft: `4px solid ${isWrong ? "#d32f2f" : "#2e7d32"}` }}>
                        <Link component={NavLink} to={`/?focus=${encodeURIComponent(`${entSchema.name}.${property.name}`)}`}
                          title="Show in graph">
                          {property.name}
                        </Link>
                      </TableCell>
                      <TableCell><ValueRenderer value={entData.propertyValues[property.name]} property={property} /></TableCell>
                      <TableCell sx={{ color: isWrong ? "error.main" : "text.disabled" }}>
                        {isWrong ? <ValueRenderer value={entData.computedValues[property.name]} property={property} /> : "same"}
                      </TableCell>
                      <TableCell align="right">
                        {isWrong && (
                          <Button size="small" color="error" onClick={() => fixMutation.mutate({ memberName: property.name })}
                            disabled={fixMutation.isLoading}>
                            Fix
                          </Button>
                        )}
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
        </Stack>
      )}

      <Stack spacing={0.5}>
        <Typography variant="h6">Properties</Typography>
        <TableContainer component={Paper}>
          <Table size="small">
            <TableBody>
              {properties.map((property) => (
                <TableRow key={property.name} hover>
                  <TableCell width={300}>
                    <Stack direction="row" spacing={1} alignItems="center">
                      <Typography variant="body2" fontWeight={500}>{property.name}</Typography>
                      {property.isPrimaryKey && <Chip size="small" label="PK" variant="outlined" />}
                    </Stack>
                  </TableCell>
                  <TableCell><ValueRenderer value={entData.propertyValues[property.name]} property={property} /></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      </Stack>

      {entSchema.navigations.length > 0 && (
        <Stack spacing={0.5}>
          <Typography variant="h6">Relationships</Typography>
          <TableContainer component={Paper}>
            <Table size="small">
              <TableBody>
                {entSchema.navigations.map((nav) => (
                  <TableRow key={nav.name} hover>
                    <TableCell width={300}>
                      <Typography variant="body2" fontWeight={500}>{nav.name}</Typography>
                    </TableCell>
                    <TableCell>
                      <NavigationRenderer navigation={nav} value={entData.referenceValues[nav.name]} sourceId={entData.id} />
                    </TableCell>
                    <TableCell width={260}>
                      <Link component={NavLink} to={`/${encodeURIComponent(nav.targetEntity)}/schema`} title={nav.targetEntity}>
                        {shortName(nav.targetEntity)}
                      </Link>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        </Stack>
      )}
    </Stack>
  );
}
