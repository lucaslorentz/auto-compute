import ViewColumnIcon from "@mui/icons-material/ViewColumn";
import { Button, LinearProgress, Paper, Stack } from "@mui/material";
import { useQueryStates } from "nuqs";
import { useState } from "react";
import { useQuery } from "react-query";
import { useParams } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntDetailsModel } from "../models";
import { EntityHeader } from "./EntityHeader";
import { LoadError } from "./LoadError";
import { ColumnsMenu, InconsistentToggle, RecordsTable, recordsUrl, explorerListPath, type RecordsQuery } from "./RecordsTable";

export function EntityItemList() {
  const { name } = useParams();

  if (!name) throw new Error("Name not informed");

  const [url, setUrl] = useQueryStates(recordsUrl);
  // How far one has paged is not part of a link
  // A page token only means something for the list it came from, however that list was changed
  const list = JSON.stringify([name, url.columnFilters, url.sortBy, url.sortDescending, url.inconsistentMember, url.since]);
  const [paging, setPaging] = useState({ rowsPerPage: 10, list, tokens: [] as string[] });

  const query: RecordsQuery = {
    include: url.include.split(",").filter(Boolean),
    filters: url.columnFilters,
    sortBy: url.sortBy,
    sortDescending: url.sortDescending,
    inconsistentMember: url.inconsistentMember,
    since: url.since,
    rowsPerPage: paging.rowsPerPage,
    tokens: paging.list === list ? paging.tokens : [],
  };

  const onChange = ({ include, filters, rowsPerPage, tokens, ...rest }: Partial<RecordsQuery>) => {
    if (rowsPerPage !== undefined || tokens !== undefined) {
      setPaging((p) => ({ rowsPerPage: rowsPerPage ?? p.rowsPerPage, list, tokens: tokens ?? query.tokens }));
    }
    void setUrl({
      ...rest,
      ...(include && { include: include.join(",") }),
      ...(filters && { columnFilters: filters }),
    });
  };

  const entSchemaQuery = useQuery(["ents", name], () => apiFetch<EntDetailsModel>(`/ents/${name}`));
  if (entSchemaQuery.error) return <LoadError what={`the records of ${name}`} error={entSchemaQuery.error} />;
  if (!entSchemaQuery.data) return <LinearProgress />;

  return (
    <Stack padding={2} spacing={2}>
      <EntityHeader entity={entSchemaQuery.data.name} view="items" explorer={explorerListPath(name, query)} actions={
        <>
          <InconsistentToggle labelled entity={name} query={query} onChange={onChange} />
          <ColumnsMenu entity={name} query={query} onChange={onChange}
            button={(open) => <Button startIcon={<ViewColumnIcon />} onClick={open}>Columns</Button>} />
        </>
      } />

      <Paper variant="outlined" sx={{ overflow: "hidden" }}>
        <RecordsTable key={name} entity={name} query={query} onChange={onChange} />
      </Paper>
    </Stack>
  );
}
