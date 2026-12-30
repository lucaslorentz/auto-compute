import ArrowBackIosNewIcon from "@mui/icons-material/ArrowBackIosNew";
import ArrowForwardIosIcon from "@mui/icons-material/ArrowForwardIos";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import RefreshIcon from "@mui/icons-material/Refresh";
import WarningIcon from "@mui/icons-material/Warning";
import ErrorOutlineIcon from "@mui/icons-material/ErrorOutline";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import {
  Alert, Box, Button, Checkbox, Divider, IconButton, LinearProgress, Link, ListSubheader, Menu, MenuItem, Select, Stack,
  Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Tooltip, Typography,
} from "@mui/material";
import { DatePicker } from "@mui/x-date-pickers";
import React, { useEffect, useRef, useState } from "react";
import { createSerializer, parseAsBoolean, parseAsIsoDate, parseAsJson, parseAsString } from "nuqs";
import { useQuery } from "react-query";
import { NavLink } from "react-router-dom";
import { apiFetch } from "../api";
import type { EntDataModel, EntDetailsModel, EntListModel, EntNavigationModel } from "../models";
import { ColumnHeaderFilter } from "./ColumnHeaderFilter";
import { colors } from "./checks";
import { LoadError } from "./LoadError";
import { NavigationFilterAutocomplete } from "./NavigationFilterAutocomplete";
import { NavigationRenderer } from "./NavigationRenderer";
import { usePeriod } from "./Period";
import { PropertyFilterInput } from "./PropertyFilterInput";
import { ValueRenderer } from "./ValueRenderer";

// What is being looked at in a list of records. Whoever shows the table keeps it: the URL, or a box on a graph
export interface RecordsQuery {
  include: string[];
  filters: Record<string, unknown>;
  sortBy: string | null;
  sortDescending: boolean;
  inconsistentMember: string | null;
  since: Date | null;
  rowsPerPage: number;
  // The page tokens passed by to get here
  tokens: string[];
}

export const DEFAULT_COLUMNS = ["Id", "ToString()"];
export const DEFAULT_QUERY: RecordsQuery = {
  include: DEFAULT_COLUMNS, filters: {}, sortBy: null, sortDescending: false, inconsistentMember: null, since: null,
  rowsPerPage: 10, tokens: [],
};

const ISO_DATE = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}/;

// Dates are stored as text, in the URL or in the browser history
export function reviveDates(filters: Record<string, unknown>) {
  return Object.fromEntries(Object.entries(filters).map(([key, value]) =>
    [key, typeof value === "string" && ISO_DATE.test(value) && !isNaN(new Date(value).getTime()) ? new Date(value) : value]));
}

// Inside the graph the table navigates there, instead of leaving for other pages
export interface GraphActions {
  // Only the records related to this one
  parent?: { entity: string; id: string; navigation: string };
  opened: Set<string>;
  onRecord: (row: string, entity: string, id: string) => void;
  onList: (row: string, navigation: EntNavigationModel) => void;
}

const useSchema = (entity: string) => useQuery(["ents", entity], () => apiFetch<EntDetailsModel>(`/ents/${entity}`));

// Changing what is listed goes back to the first page
type Change = (patch: Partial<RecordsQuery>) => void;
const useApply = (onChange: Change) => (patch: Partial<RecordsQuery>) => onChange({ tokens: [], ...patch });

// How a list is written in the URL of the records page, shared with whoever links to it
export const recordsUrl = {
  include: parseAsString.withDefault(DEFAULT_COLUMNS.join(",")),
  inconsistentMember: parseAsString,
  since: parseAsIsoDate,
  sortBy: parseAsString,
  sortDescending: parseAsBoolean.withDefault(false),
  columnFilters: parseAsJson<Record<string, unknown>>((v) => reviveDates(v as Record<string, unknown>)).withDefault({}),
};
const serializeRecords = createSerializer(recordsUrl);

// The state of a list as URL parameters, from its first page
const recordsSearch = ({ include, filters, sortBy, sortDescending, inconsistentMember, since }: RecordsQuery) => serializeRecords({
  include: include.join(","), inconsistentMember, since, sortBy, sortDescending,
  columnFilters: Object.keys(filters).length ? filters : null,
});

// The records page showing what this list shows
export const recordsPath = (entity: string, query: RecordsQuery) => `/${encodeURIComponent(entity)}/items${recordsSearch(query)}`;

// The data explorer with the list of this entity showing the same
export const explorerListPath = (entity: string, query: RecordsQuery) =>
  `/records?${[`add=${encodeURIComponent(`all:${entity}`)}`, recordsSearch(query).slice(1)].filter(Boolean).join("&")}`;

// The other way round: the list that URL parameters describe
export function readRecords(search: string): Pick<RecordsQuery, "include" | "filters" | "sortBy" | "sortDescending" | "inconsistentMember" | "since"> {
  const params = new URLSearchParams(search);
  const read = <T,>(key: string, parser: { parse: (value: string) => T | null }) => {
    const value = params.get(key);
    return value === null ? null : parser.parse(value);
  };
  return {
    include: (read("include", recordsUrl.include) ?? DEFAULT_COLUMNS.join(",")).split(",").filter(Boolean),
    filters: read("columnFilters", recordsUrl.columnFilters) ?? {},
    sortBy: read("sortBy", recordsUrl.sortBy),
    sortDescending: read("sortDescending", recordsUrl.sortDescending) ?? false,
    inconsistentMember: read("inconsistentMember", recordsUrl.inconsistentMember),
    since: read("since", recordsUrl.since),
  };
}

export function ColumnsMenu({ entity, query, onChange, button }: {
  entity: string; query: RecordsQuery; onChange: Change; button: (open: (event: React.MouseEvent<HTMLElement>) => void) => React.ReactNode;
}) {
  const [anchorEl, setAnchorEl] = useState<null | HTMLElement>(null);
  const [columnSearch, setColumnSearch] = useState("");
  const entSchema = useSchema(entity).data;
  const apply = useApply(onChange);
  const { include } = query;

  const handleMenuClose = () => {
    setAnchorEl(null);
    setColumnSearch("");
  };

  // A column that leaves takes its filters with it
  const toggleInclude = (id: string) => {
    if (!include.includes(id)) return onChange({ include: [...include, id] });
    const filters = { ...query.filters };
    FILTER_SUFFIXES.forEach((suffix) => delete filters[id + suffix]);
    apply({
      include: include.filter((x) => x !== id), filters,
      ...(query.inconsistentMember === id && { inconsistentMember: null }),
    });
  };

  return (
    // Or the clicks on the menu reach what is around the button
    <Box component="span" onClick={(e: React.MouseEvent) => e.stopPropagation()}>
      {button((e) => setAnchorEl(e.currentTarget))}
      {entSchema && (
          <Menu
            anchorEl={anchorEl}
            open={Boolean(anchorEl)}
            onClose={handleMenuClose}
            MenuListProps={{ disablePadding: true }}
            PaperProps={{ sx: { maxHeight: 400, width: 300 } }}
          >
            <Box
              sx={{
                p: 1,
                position: "sticky",
                top: 0,
                bgcolor: "white",
                zIndex: 2,
              }}
            >
              <TextField
                size="small"
                fullWidth
                placeholder="Search columns..."
                value={columnSearch}
                onChange={(e) => setColumnSearch(e.target.value)}
                onKeyDown={(e) => e.key !== "Escape" && e.stopPropagation()}
                inputRef={(e) => setTimeout(() => e?.focus(), 0)}
              />
              <Button
                size="small"
                fullWidth
                sx={{ mt: 0.5 }}
                onClick={() => apply({ include: DEFAULT_COLUMNS })}
              >
                Reset to default
              </Button>
            </Box>
            <Divider />
            {entSchema.properties.filter((p) =>
              p.name.toLowerCase().includes(columnSearch.toLowerCase())
            ).length > 0 && (
                <>
                  <ListSubheader disableSticky>Properties</ListSubheader>
                  {entSchema.properties
                    .filter((p) => p.name.toLowerCase().includes(columnSearch.toLowerCase()))
                    .map((property) => (
                      <MenuItem key={property.name} sx={{ py: 0 }} onClick={() => toggleInclude(property.name)}>
                        <Checkbox size="small" checked={include.includes(property.name)} />
                        <Typography variant="body2">{property.name}</Typography>
                      </MenuItem>
                    ))}
                </>
              )}
            {entSchema.navigations.filter((n) =>
              n.name.toLowerCase().includes(columnSearch.toLowerCase())
            ).length > 0 && (
                <>
                  <ListSubheader disableSticky>Navigations</ListSubheader>
                  {entSchema.navigations
                    .filter((n) => n.name.toLowerCase().includes(columnSearch.toLowerCase()))
                    .map((nav) => (
                      <MenuItem key={nav.name} sx={{ py: 0 }} onClick={() => toggleInclude(nav.name)}>
                        <Checkbox size="small" checked={include.includes(nav.name)} />
                        <Typography variant="body2">{nav.name}</Typography>
                      </MenuItem>
                    ))}
                </>
              )}
            {entSchema.methods.filter((m) =>
              m.name.toLowerCase().includes(columnSearch.toLowerCase())
            ).length > 0 && (
                <>
                  <ListSubheader disableSticky>Methods</ListSubheader>
                  {entSchema.methods
                    .filter((m) => m.name.toLowerCase().includes(columnSearch.toLowerCase()))
                    .map((method) => (
                      <MenuItem key={method.name} sx={{ py: 0 }} onClick={() => toggleInclude(method.name)}>
                        <Checkbox size="small" checked={include.includes(method.name)} />
                        <Typography variant="body2">{method.name}</Typography>
                      </MenuItem>
                    ))}
                </>
              )}
          </Menu>
      )}
    </Box>
  );
}

// Stands for every computed, where one member is expected
export const ANY = "*";

// The parameters one column can be filtered by
const FILTER_SUFFIXES = ["", "_contains", "_startswith", "_endswith", "_gte", "_lte"];
// Showing only the inconsistent records: switched on and off beside the other actions, detailed in a line above them
function useInconsistent(entity: string, query: RecordsQuery, onChange: Change) {
  const [period] = usePeriod();
  const schema = useSchema(entity).data;
  const computeds = [...schema?.properties ?? [], ...schema?.navigations ?? []].filter((m) => m.computed);
  const apply = useApply(onChange);
  const { since } = query;

  const choose = (member: string | null) => apply(member
    ? { inconsistentMember: member, since: since ?? period.since }
    : { inconsistentMember: null, since: null });

  return { computeds, choose, apply };
}

export function InconsistentToggle({ entity, query, onChange, labelled }: {
  entity: string; query: RecordsQuery; onChange: Change; labelled?: boolean;
}) {
  const { computeds, choose } = useInconsistent(entity, query, onChange);
  const on = !!query.inconsistentMember;

  if (!computeds.length) return null;

  if (labelled) return (
    <Button startIcon={<ErrorOutlineIcon />} aria-pressed={on} onClick={() => choose(on ? null : ANY)}
      {...(on && { variant: "contained", color: "error" })}>
      Only inconsistent
    </Button>
  );

  return (
    <Tooltip title={on ? "Show all records" : "Only inconsistent records"}>
      <IconButton size="small" aria-label="Only inconsistent records" aria-pressed={on}
        onClick={(e) => { e.stopPropagation(); choose(on ? null : ANY); }}
        sx={on ? { color: "white", bgcolor: "error.main", "&:hover": { bgcolor: "error.dark" } } : undefined}>
        <ErrorOutlineIcon fontSize="small" />
      </IconButton>
    </Tooltip>
  );
}

function InconsistentBar({ entity, query, onChange, dense }: {
  entity: string; query: RecordsQuery; onChange: Change; dense?: boolean;
}) {
  const { computeds, choose, apply } = useInconsistent(entity, query, onChange);
  const { inconsistentMember, since } = query;

  if (!inconsistentMember || !computeds.length) return null;

  const text = { fontSize: dense ? 12 : 14 };

  return (
    <Stack direction="row" alignItems="center" flexWrap="wrap" columnGap={1} className={dense ? "nodrag" : undefined}
      sx={{ flexShrink: 0, px: dense ? 1 : 2, minHeight: 34, borderBottom: "1px solid #e0e0e0", bgcolor: "#ffebee" }}>
      <Typography sx={text}>Inconsistent in</Typography>
      <Select variant="standard" sx={text} value={inconsistentMember} onChange={(e) => choose(e.target.value)}>
        <MenuItem value={ANY}>any computed</MenuItem>
        {computeds.map((p) => <MenuItem key={p.name} value={p.name}>{p.name}</MenuItem>)}
      </Select>
      <Typography sx={text}>since</Typography>
      <DatePicker value={since} onChange={(value) => apply({ since: value })}
        slotProps={{ textField: { variant: "standard", sx: { width: 130, "& .MuiInputBase-root": text } } }} />
    </Stack>
  );
}

export function RecordsTable({ entity: name, query, onChange, graph }: {
  entity: string; query: RecordsQuery; onChange: Change; graph?: GraphActions;
}) {
  const apply = useApply(onChange);
  const { include, inconsistentMember, since, sortBy, sortDescending, rowsPerPage, tokens } = query;
  const pageToken = tokens[tokens.length - 1] ?? null;
  // The computed being filtered on is shown for as long as the filter is on, without becoming a chosen column
  const columns = inconsistentMember && inconsistentMember !== ANY && !include.includes(inconsistentMember)
    ? [...include, inconsistentMember] : include;
  const applied = JSON.stringify(query.filters);
  const parent = graph?.parent;

  // Typing changes the draft at once; the list follows after a pause, or when the filter menu closes
  const [columnFilters, setDraft] = useState(query.filters);
  const timer = useRef<ReturnType<typeof setTimeout>>();
  const pending = useRef<Record<string, unknown> | null>(null);
  const menuOpen = useRef(false);

  useEffect(() => {
    if (pending.current === null) setDraft(query.filters);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [applied]);
  useEffect(() => () => clearTimeout(timer.current), []);

  const commit = (filters: Record<string, unknown>) => {
    clearTimeout(timer.current);
    pending.current = null;
    apply({ filters });
  };

  const setColumnFilters = (updater: (prev: Record<string, unknown>) => Record<string, unknown>) => {
    setDraft((prev) => {
      const next = updater(prev);
      clearTimeout(timer.current);
      pending.current = next;
      timer.current = setTimeout(() => { if (!menuOpen.current) commit(next); }, 500);
      return next;
    });
  };
  const openFilterMenu = () => { menuOpen.current = true; };
  const closeFilterMenu = () => {
    menuOpen.current = false;
    if (pending.current !== null) commit(pending.current);
  };

  const clearColumn = (column: string) => {
    const filters = { ...columnFilters };
    FILTER_SUFFIXES.forEach((suffix) => delete filters[column + suffix]);
    clearTimeout(timer.current);
    pending.current = null;
    setDraft(filters);
    apply({ filters, ...(inconsistentMember === column && { inconsistentMember: null }) });
  };

  const handleSort = (property: string | null, descending: boolean) =>
    apply({ sortBy: property, sortDescending: property !== null && descending });

  const entSchemaQuery = useSchema(name);
  const entListQuery = useQuery(
    ["ents", name, "items", { columns, inconsistentMember, since, pageToken, rowsPerPage, sortBy, sortDescending, applied, parent, rows: !!graph }],
    () => {
      const params = new URLSearchParams({ include: columns.join(","), pageSize: String(rowsPerPage) });
      if (inconsistentMember) params.append("inconsistentMember", inconsistentMember);
      if (pageToken) params.append("pageToken", pageToken);
      if (since && inconsistentMember) params.append("since", since.toJSON());
      if (sortBy) {
        params.append("sortBy", sortBy);
        params.append("sortDescending", String(sortDescending));
      }
      Object.entries(query.filters).forEach(([key, value]) => {
        if (value) params.append(`f_${key}`, value instanceof Date ? value.toJSON() : String(value));
      });
      if (parent) {
        params.append("parentEntity", parent.entity);
        params.append("parentId", parent.id);
        params.append("navigation", parent.navigation);
      }
      // Whether any computed of the row is wrong: always in the graph, and when the list is not about one of them
      if (graph || inconsistentMember === ANY) params.append("check", "true");
      return apiFetch<EntListModel>(`/ents/${name}/items?${params}`);
    },
    { keepPreviousData: true },
  );

  const entSchema = entSchemaQuery.data;
  const entList = entListQuery.data;

  if (entSchemaQuery.error) return <LoadError what={`the records of ${name}`} error={entSchemaQuery.error} />;
  if (!entSchema) return <LinearProgress />;

  const includedProperties = entSchema.properties.filter((p) => columns.includes(p.name));
  const includedNavigations = entSchema.navigations.filter((n) => columns.includes(n.name));
  const includedMethods = entSchema.methods.filter((m) => columns.includes(m.name));

  const rowMark = (entity: EntDataModel) => {
    const state = entity.wrong?.length ? "bad" : entity.failed ? "error" : "ok";
    return (
      <Box component="span" title={entity.wrong?.length ? `Wrong: ${entity.wrong.join(", ")}` : undefined}
        sx={{ color: colors[state].main, fontWeight: 700 }}>{colors[state].icon}</Box>
    );
  };

  // In the graph, links open boxes there
  const openLink = (e: React.MouseEvent, open: () => void) => {
    e.stopPropagation();
    open();
  };
  const navigationCell = (entity: EntDataModel, navigation: EntNavigationModel) => {
    const value = entity.referenceValues[navigation.name];
    if (!graph) return <NavigationRenderer navigation={navigation} value={value} sourceId={entity.id} />;
    if (navigation.isCollection ? !value?.count : value == null) return <NavigationRenderer navigation={navigation} value={value} sourceId={entity.id} />;
    const row = String(entity.id);
    return (
      <Link component="button" textAlign="left" onClick={(e: React.MouseEvent) => openLink(e, () => (navigation.isCollection
        ? graph.onList(row, navigation)
        : graph.onRecord(row, navigation.targetEntity, String(value!.id))))}>
        {navigation.isCollection ? `${value!.count} items` : value!.toStringValue ?? String(value!.id)}
      </Link>
    );
  };

  return (
    <Box sx={graph ? { height: "100%", display: "flex", flexDirection: "column" } : undefined}>
      <InconsistentBar entity={name} query={query} onChange={onChange} dense={!!graph} />
      {entListQuery.isFetching && <LinearProgress />}
      {entListQuery.error ? (
        <Alert severity="error" action={<Button size="small" onClick={() => apply({ filters: {}, sortBy: null, inconsistentMember: null, since: null })}>Clear filters</Button>}>
          Could not load the records: {(entListQuery.error as Error).message}
        </Alert>
      ) : null}
      <TableContainer className={graph ? "nodrag nowheel" : undefined} data-scroll sx={graph ? { flexGrow: 1, minHeight: 0 } : undefined}>
        <Table stickyHeader size="small" sx={{
          tableLayout: graph ? "auto" : "fixed", lineBreak: graph ? undefined : "anywhere",
          "& .MuiTableCell-stickyHeader": { backgroundColor: "#f5f5f5" },
          ...(!graph && { "& .MuiTableCell-root": { py: 1.25 } }),
          ...(graph && { "& .MuiTableCell-root": { fontSize: 12, px: 1, py: 0.5, whiteSpace: "nowrap", maxWidth: 260, overflow: "hidden", textOverflow: "ellipsis" } }),
        }}>
            <TableHead>
              <TableRow>
                <TableCell sx={{ width: graph ? 28 : inconsistentMember === ANY ? 88 : 56 }} />
                {includedProperties.map((property) => {
                  const exactValue = columnFilters[property.name];
                  // Each way of matching text reads differently in the header
                  const text = [["_contains", "~ ", ""], ["_startswith", "", "…"], ["_endswith", "…", ""]]
                    .flatMap(([suffix, before, after]) => (columnFilters[property.name + suffix]
                      ? [`${before}${columnFilters[property.name + suffix]}${after}`] : []))
                    .join(", ");
                  const gte = columnFilters[`${property.name}_gte`];
                  const lte = columnFilters[`${property.name}_lte`];
                  const isDateOnly = property.clrType.toLowerCase().includes("dateonly");

                  function formatValue(val: unknown): string {
                    if (property.enumItems) {
                      return property.enumItems[String(val)]?.label || String(val);
                    } else if (val instanceof Date || (typeof val === "string" && val && !isNaN(new Date(val).getTime()) && (isDateOnly || String(val).includes("T")))) {
                      const d = val instanceof Date ? val : new Date(String(val));
                      return isDateOnly
                        ? d.toISOString().split("T")[0]
                        : d.toISOString().replace("T", " ").substring(0, 19);
                    } else {
                      return String(val);
                    }
                  }

                  let activeValue: string | undefined;
                  if (exactValue) {
                    activeValue = formatValue(exactValue);
                  } else if (text) {
                    activeValue = text;
                  } else if (gte || lte) {
                    const displayGte = gte ? formatValue(gte) : "*";
                    const displayLte = lte ? formatValue(lte) : "*";
                    activeValue = `${displayGte} - ${displayLte}`;
                  }

                  return (
                    <TableCell key={property.name} sx={{ verticalAlign: "top" }}>
                      <ColumnHeaderFilter
                        label={property.name}
                        property={property.name}
                        active={!!(exactValue || text || gte || lte || inconsistentMember === property.name)}
                        activeValue={activeValue}
                        sortBy={sortBy}
                        sortDescending={sortDescending}
                        onSort={handleSort}
                        onFilterMenuOpen={openFilterMenu}
                        onFilterMenuClose={closeFilterMenu}
                        onClear={() => clearColumn(property.name)}
                      >
                        <PropertyFilterInput
                          property={property}
                          values={columnFilters}
                          onChange={(key, val) =>
                            setColumnFilters((prev) => ({ ...prev, [key]: val }))
                          }
                        />
                      </ColumnHeaderFilter>
                    </TableCell>
                  );
                })}
                {includedNavigations.map((nav) => (
                  <TableCell key={nav.name} sx={{ verticalAlign: "top" }}>
                    <ColumnHeaderFilter
                      label={nav.name}
                      property={nav.name}
                      active={!!columnFilters[nav.name]}
                      activeValue={String(columnFilters[nav.name])}
                      sortBy={sortBy}
                      sortDescending={sortDescending}
                      onSort={handleSort}
                      onFilterMenuOpen={openFilterMenu}
                      onFilterMenuClose={closeFilterMenu}
                      onClear={() => clearColumn(nav.name)}
                    >
                      {!nav.isCollection && (
                        <NavigationFilterAutocomplete
                          targetEntity={nav.targetEntity}
                          value={columnFilters[nav.name] || ""}
                          onChange={(val) =>
                            setColumnFilters((prev) => ({ ...prev, [nav.name]: val }))
                          }
                        />
                      )}
                    </ColumnHeaderFilter>
                  </TableCell>
                ))}
                {includedMethods.map((method) => (
                  <TableCell key={method.name} sx={{ verticalAlign: "top" }}>
                    <ColumnHeaderFilter label={method.name} hideButton>
                      <Typography variant="subtitle2" sx={{ fontWeight: "bold" }}>
                        {method.name}
                      </Typography>
                    </ColumnHeaderFilter>
                  </TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {entList?.entities.map((entity, entityIndex) => {
                const row = String(entity.id);
                return (
                <TableRow hover key={entityIndex} {...(graph && {
                  "data-item": row, title: "Click to open this record", selected: graph.opened.has(row),
                  onClick: () => graph.onRecord(row, entSchema.name, row), sx: { cursor: "pointer" },
                })}>
                  <TableCell align="center">
                    {graph ? rowMark(entity) : (
                      <Stack direction="row" alignItems="center" justifyContent="center" spacing={0.5} sx={{ my: -0.75 }}>
                      {inconsistentMember === ANY && rowMark(entity)}
                      <Tooltip title="Open in the data explorer">
                        <IconButton size="small" component={NavLink}
                          to={`/records?add=${encodeURIComponent(`${entSchema.name}#${entity.id}`)}`}>
                          <AccountTreeIcon sx={{ fontSize: 16 }} />
                        </IconButton>
                      </Tooltip>
                      </Stack>
                    )}
                  </TableCell>
                  {includedProperties.map((property) => {
                    const value = entity.propertyValues[property.name];
                    const computedValue = entity.computedValues[property.name];
                    const isConsistent = entity.membersConsistency[property.name] === true;

                    return (
                      <TableCell key={property.name}>
                        <Stack direction="row" spacing={1} alignItems="center">
                          <Box sx={{ flex: 1, display: "flex", alignItems: "center", gap: 1 }}>
                            {property.isPrimaryKey && !graph ? (
                              <Link component={NavLink} fontWeight={600}
                                to={`/${encodeURIComponent(entSchema.name)}/items/${encodeURIComponent(String(entity.id))}`}>
                                <ValueRenderer value={value} property={property} />
                              </Link>
                            ) : (
                              <ValueRenderer value={value} property={property} />
                            )}
                            {property.computed && !isConsistent && (
                              <Box sx={{ color: "success.main", display: "flex", alignItems: "center", gap: 1 }}>
                                <span>→</span> <ValueRenderer value={computedValue} property={property} />
                              </Box>
                            )}
                          </Box>
                          {property.computed && (
                            isConsistent ? (
                              <Tooltip title="Consistent">
                                <CheckCircleIcon color="success" sx={{ fontSize: 16 }} />
                              </Tooltip>
                            ) : (
                              <Tooltip title={`Inconsistent! Computed value is: ${JSON.stringify(computedValue)}`}>
                                <WarningIcon color="warning" fontSize="small" />
                              </Tooltip>
                            )
                          )}
                        </Stack>
                      </TableCell>
                    );
                  })}
                  {includedNavigations.map((navigation) => (
                    <TableCell key={navigation.name}>{navigationCell(entity, navigation)}</TableCell>
                  ))}
                  {includedMethods.map((method) => (
                    <TableCell key={method.name}>
                      <ValueRenderer value={entity.methodValues[method.name]} property={method} />
                    </TableCell>
                  ))}
                </TableRow>
                );
              })}
              {entList?.entities.length === 0 && !entListQuery.isLoading && (
                <TableRow>
                  <TableCell
                    colSpan={1 + includedProperties.length + includedNavigations.length + includedMethods.length}
                    align="center"
                    sx={{ py: 4, color: "text.secondary" }}
                  >
                    No data found
                  </TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </TableContainer>

        <Stack direction="row" alignItems="center" justifyContent={graph ? "space-between" : "center"}
          sx={{ p: graph ? 0.5 : 1, px: graph ? 1.5 : 2, borderTop: "1px solid rgba(0,0,0,0.12)", position: "relative", flexShrink: 0 }}>
          <Stack direction="row" spacing={1} alignItems="center" sx={graph ? undefined : { position: "absolute", left: 16 }}>
            <Typography variant="body2" color="text.secondary">{graph ? "Rows:" : "Rows per page:"}</Typography>
            <Select size="small" value={rowsPerPage} className="nodrag"
              onChange={(e) => apply({ rowsPerPage: Number(e.target.value) })}
              sx={{ height: graph ? 26 : 32, bgcolor: "white", fontSize: graph ? 12 : undefined }}>
              {[10, 25, 50, 100].map((n) => (
                <MenuItem key={n} value={n}>{n}</MenuItem>
              ))}
            </Select>
            {!graph && (
              <IconButton size="small" onClick={() => entListQuery.refetch()} disabled={entListQuery.isFetching} sx={{ ml: 1 }}>
                <RefreshIcon fontSize="small" />
              </IconButton>
            )}
          </Stack>

          <Stack direction="row" spacing={1} alignItems="center">
            <IconButton size="small" title="Previous page" onClick={() => onChange({ tokens: tokens.slice(0, -1) })} disabled={!tokens.length}>
              <ArrowBackIosNewIcon fontSize="small" />
            </IconButton>
            <Typography variant="body2" color="text.secondary">Page {tokens.length + 1}</Typography>
            <IconButton size="small" title="Next page" disabled={!entList?.hasNextPage}
              onClick={() => entList?.nextPageToken && onChange({ tokens: [...tokens, String(entList.nextPageToken)] })}>
              <ArrowForwardIosIcon fontSize="small" />
            </IconButton>
          </Stack>
        </Stack>
    </Box>
  );
}
