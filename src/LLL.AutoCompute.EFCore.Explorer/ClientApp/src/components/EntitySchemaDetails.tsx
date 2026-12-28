import {
  Chip, LinearProgress, Link, Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead,
  TableRow, TextField, Typography,
} from "@mui/material";
import { useState } from "react";
import { useQuery } from "react-query";
import { NavLink, useParams, useSearchParams } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntComputedModel, EntDetailsModel } from "../models";
import { loadedOnly, resultKey } from "../results";
import { colors, ComputedDrawer, ObserverDrawer, shortName, statusOf, useChecks } from "./checks";
import { Reads } from "./ComputedTable";
import { EntityHeader } from "./EntityHeader";
import { LoadError } from "./LoadError";
import { usePeriod } from "./Period";
import { useScrollToAnchor } from "./useScrollToAnchor";

interface Member {
  name: string;
  type: React.ReactNode;
  tags: string[];
  computed: EntComputedModel | null;
}

function Section({ title, count, children }: { title: string; count: number; children: React.ReactNode }) {
  if (!count) return null;
  return (
    <Stack spacing={0.5}>
      <Typography variant="h6">{title} <Typography component="span" color="text.secondary">({count})</Typography></Typography>
      <TableContainer component={Paper}>
        <Table size="small" sx={{ tableLayout: "fixed" }}>{children}</Table>
      </TableContainer>
    </Stack>
  );
}

export function EntitySchemaDetails() {
  const { name } = useParams();
  useScrollToAnchor();
  const schemaQuery = useQuery(["ents", name], () => apiFetch<EntDetailsModel>(`/ents/${name}`), { enabled: !!name, retry: false });
  const schema = schemaQuery.data;
  const [period] = usePeriod();
  const { results } = useChecks(period);
  const [filter, setFilter] = useState("");
  // The computed open on the side lives in the URL: it survives a reload, can be shared, and back closes it
  const [search, setSearch] = useSearchParams();
  const member = search.get("member");
  const open = (params: Record<string, string>) => setSearch(params);
  const select = (name: string | null) => open(name ? { member: name } : {});

  if (schemaQuery.error) return <LoadError what={name!} error={schemaQuery.error} />;
  if (!schema) return <LinearProgress />;

  const visible = (m: Member) => m.name.toLowerCase().includes(filter.trim().toLowerCase());

  const properties: Member[] = schema.properties.map((p) => ({
    name: p.name,
    type: p.clrType,
    tags: [p.isPrimaryKey && "PK", p.isShadow && "shadow"].filter(Boolean) as string[],
    computed: p.computed,
  }));
  const navigations: Member[] = schema.navigations.map((n) => ({
    name: n.name,
    type: <Link component={NavLink} to={`/${encodeURIComponent(n.targetEntity)}/schema`} title={n.targetEntity}>{shortName(n.targetEntity)}</Link>,
    tags: n.isCollection ? ["collection"] : [],
    computed: n.computed,
  }));

  const nameCell = (m: Member, color?: string) => (
    <TableCell width={300} sx={color ? { borderLeft: `4px solid ${color}` } : undefined}>
      <Stack direction="row" spacing={0.5} alignItems="center">
        <Typography variant="body2" fontWeight={color ? 700 : 400}>{m.name}</Typography>
        {m.tags.map((t) => <Chip key={t} size="small" label={t} variant="outlined" />)}
      </Stack>
    </TableCell>
  );
  const typeCell = (m: Member) => (
    <TableCell width={280}><Typography variant="body2" color="text.secondary">{m.type}</Typography></TableCell>
  );
  // The same widths in every table, so their columns line up; the last one takes what is left
  const head = (...titles: string[]) => (
    <TableHead>
      <TableRow>{titles.map((t, i) => <TableCell key={t} width={i === titles.length - 1 ? undefined : [300, 280][i]}>{t}</TableCell>)}</TableRow>
    </TableHead>
  );

  // The computeds are listed apart, whether they are properties or relationships
  const computeds = [...properties, ...navigations].filter((m) => m.computed && visible(m));
  const plain = (rows: Member[]) => rows.filter((m) => !m.computed && visible(m));
  const members = (rows: Member[]) => (
    <>
      {head("Name", "Type")}
      <TableBody>
        {rows.map((m) => <TableRow key={m.name} id={m.name}>{nameCell(m)}{typeCell(m)}</TableRow>)}
      </TableBody>
    </>
  );
  const shownProperties = plain(properties);
  const shownNavigations = plain(navigations);

  return (
    <Stack padding={2} spacing={2}>
      <EntityHeader entity={schema.name} view="schema" />
      <TextField size="small" label="Filter members" value={filter} onChange={(e) => setFilter(e.target.value)} sx={{ width: 320 }} />

      <Section title="Computeds" count={computeds.length}>
        {head("Name", "Type", "Last check")}
        <TableBody>
          {computeds.map((m) => {
            const status = statusOf(results[resultKey(schema.name, m.name)]);
            return (
              <TableRow key={m.name} id={m.name} hover sx={{ cursor: "pointer" }} onClick={() => select(m.name)}>
                {nameCell(m, colors[status.state].main)}
                {typeCell(m)}
                <TableCell>
                  <Typography variant="body2" color={colors[status.state].main} fontWeight={600}>
                    {colors[status.state].icon} {status.detail}
                  </Typography>
                </TableCell>
              </TableRow>
            );
          })}
        </TableBody>
      </Section>

      <Section title="Observers" count={schema.observers.length}>
        {head("Name", "Reads")}
        <TableBody>
          {schema.observers.map((o) => (
            <TableRow key={o.name} id={o.name} hover sx={{ cursor: "pointer" }} onClick={() => open({ observer: o.name })}>
              <TableCell sx={{ fontWeight: 600 }}>{o.name}</TableCell>
              <TableCell><Reads reads={o.dependencies ?? []} statuses={new Map()} loaded={loadedOnly(o)} /></TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Section>

      <Section title="Properties" count={shownProperties.length}>{members(shownProperties)}</Section>
      <Section title="Relationships" count={shownNavigations.length}>{members(shownNavigations)}</Section>

      <Section title="Methods" count={schema.methods.length}>
        <TableBody>
          {schema.methods.map((method) => (
            <TableRow key={method.name}>
              <TableCell width={300}>{method.name}</TableCell>
              <TableCell><Typography variant="body2" color="text.secondary">{method.clrType}</Typography></TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Section>

      <ObserverDrawer observer={schema.observers.find((o) => o.name === search.get("observer")) ?? null} onClose={() => open({})} />
      <ComputedDrawer computed={[...properties, ...navigations].find((m) => m.name === member)?.computed ?? null} period={period} onClose={() => select(null)} />
    </Stack>
  );
}
