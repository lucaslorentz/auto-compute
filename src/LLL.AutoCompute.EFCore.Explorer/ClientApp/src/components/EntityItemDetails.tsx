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
import React, { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "react-query";
import { NavLink, useParams } from "react-router-dom";
import { apiFetch, apiPost } from "../api";
import type { EntDataModel, EntDetailsModel, EntityReferenceModel } from "../models";
import { NavigationRenderer } from "./NavigationRenderer";
import { ValueRenderer } from "./ValueRenderer";
import { EntityHeader } from "./EntityHeader";
import { LoadError } from "./LoadError";
import { shortName } from "./checks";
import { RecordComputedDrawer } from "./RecordComputedDrawer";
import { describe } from "./recordData";

export function EntityItemDetails() {
  const { name, id } = useParams();

  const entSchemaQuery = useQuery(["ents", name], () => apiFetch<EntDetailsModel>(`/ents/${name}`), { enabled: !!name });
  const entDataQuery = useQuery(["ents", name, "items", id], () => apiFetch<EntDataModel>(`/ents/${name}/items/${id}`), { enabled: !!name && !!id, retry: false });

  const [picked, setPicked] = useState<string | null>(null);
  const queryClient = useQueryClient();
  const fixMutation = useMutation({
    mutationFn: async ({ memberName }: { memberName?: string }) => {
      await apiPost(`/ents/${name}/items/${id}/fix`, { memberName });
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

  const computedNavigations = entSchema.navigations.filter((n) => n.computed);
  const computeds = [...entSchema.properties.filter((p) => p.computed), ...computedNavigations];
  const wrong = computeds.filter((c) => entData.membersConsistency[c.name] !== true);
  const properties = entSchema.properties.filter((p) => !p.computed);

  return (
    <Stack padding={2} spacing={2}>
      <EntityHeader entity={entSchema.name} view="items" record={String(entData.id)} actions={
        wrong.length ? (
          <Button color="error" variant="contained" startIcon={<AutoFixNormalIcon />}
            onClick={() => fixMutation.mutate({})} disabled={fixMutation.isLoading}>
            Fix all
          </Button>
        ) : undefined
      } />

      {computeds.length > 0 && (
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
                {[...wrong, ...computeds.filter((c) => !wrong.includes(c))].map((member) => {
                  const isWrong = wrong.includes(member);
                  return (
                    <TableRow key={member.name} hover>
                      <TableCell sx={{ fontWeight: 600, borderLeft: `4px solid ${isWrong ? "#d32f2f" : "#2e7d32"}` }}>
                        <Link component="button" variant="body2" fontWeight={600} title="Details"
                          onClick={() => setPicked(member.name)}>
                          {member.name}
                        </Link>
                      </TableCell>
                      <TableCell>
                        {"targetEntity" in member
                          ? <NavigationRenderer navigation={member} value={entData.referenceValues[member.name]} sourceId={entData.id} />
                          : <ValueRenderer value={entData.propertyValues[member.name]} property={member} />}
                      </TableCell>
                      <TableCell sx={{ color: isWrong ? "error.main" : "text.disabled" }}>
                        {!isWrong ? "same" : !("targetEntity" in member)
                          ? <ValueRenderer value={entData.computedValues[member.name]} property={member} />
                          // A collection is only told to be wrong
                          : member.isCollection ? "different"
                          : <NavigationRenderer navigation={member}
                              value={entData.computedValues[member.name] as EntityReferenceModel | undefined} sourceId={entData.id} />}
                      </TableCell>
                      <TableCell align="right">
                        {isWrong && (
                          <Button size="small" color="error" onClick={() => fixMutation.mutate({ memberName: member.name })}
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

      <RecordComputedDrawer record={{ entity: entSchema.name, key: id! }} onClose={() => setPicked(null)}
        value={describe(entSchema, entData).computeds.find((c) => c.member === picked)} />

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
