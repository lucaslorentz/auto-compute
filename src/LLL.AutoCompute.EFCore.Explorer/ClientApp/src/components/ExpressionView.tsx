import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import OpenInFullIcon from "@mui/icons-material/OpenInFull";
import CloseIcon from "@mui/icons-material/Close";
import { IconAction } from "./IconAction";
import { Box, Dialog, DialogContent, DialogTitle, Stack, ToggleButton, ToggleButtonGroup, Typography } from "@mui/material";
import { useState } from "react";
import { useQuery } from "react-query";
import Prism from "prismjs";
import "prismjs/components/prism-csharp";
import { apiFetch } from "../api";
import type { EntComputedModel, ExpressionPart } from "../models";
import { resultKey } from "../results";
import { shortName } from "./checks";

const COLORS: Record<string, string> = {
  comment: "#6a737d", string: "#2e7d32", char: "#2e7d32", keyword: "#7b1fa2", boolean: "#7b1fa2", number: "#c62828",
  function: "#1565c0", operator: "#b26a00",
};

type Link = ExpressionPart["links"][number] & { open: boolean };

// Elements instead of the HTML Prism writes, so nothing of the text is ever read as markup. A link is a name, which
// Prism keeps within one of its strings
function highlight(token: Prism.TokenStream, links: Link[], onToggle: (id: string) => void) {
  let offset = 0;
  let key = 0;

  const text = (value: string): React.ReactNode[] => {
    const start = offset;
    offset += value.length;
    const parts: React.ReactNode[] = [];
    let from = 0;
    for (const link of links) {
      const at = link.start - start;
      if (at < 0 || at >= value.length) continue;
      parts.push(value.slice(from, at),
        <Box component="span" key={key++} onClick={() => onToggle(link.id)} title={link.open ? "Close" : "Open"}
          sx={{ cursor: "pointer", textDecoration: "underline", textDecorationStyle: link.open ? "solid" : "dotted",
            textUnderlineOffset: "3px", "&:hover": { bgcolor: "#e3f2fd" } }}>
          {value.slice(at, at + link.length)}
        </Box>);
      from = at + link.length;
    }
    parts.push(value.slice(from));
    return parts;
  };

  const walk = (stream: Prism.TokenStream): React.ReactNode => {
    if (typeof stream === "string") return text(stream);
    if (Array.isArray(stream)) return stream.map(walk);
    return (
      <span key={key++} style={{ color: COLORS[stream.type], fontWeight: stream.type === "operator" ? 700 : undefined }}>
        {walk(stream.content)}
      </span>
    );
  };

  return walk(token);
}

function Code({ text, large, links = [], onToggle = () => {} }:
  { text: string; large?: boolean; links?: Link[]; onToggle?: (id: string) => void }) {
  return (
    <Box component="pre" sx={{
      whiteSpace: "pre", overflow: "auto", bgcolor: "#f7f8fa", border: "1px solid #e5e7eb", p: 1.5, borderRadius: 1, m: 0,
      fontSize: large ? 13 : 12, lineHeight: 1.6,
      // A long one scrolls, leaving what is opened from it within reach
      maxHeight: large ? "60vh" : 320,
    }}>
      {highlight(Prism.tokenize(text, Prism.languages.csharp), links, onToggle)}
    </Box>
  );
}

// A computed, method or property the expression uses, which can be opened to see its own expression
interface Inner { id: string; name: string; rawExpression: ExpressionPart }

// The computeds, methods and properties written in an expression
function innerOf(source: ExpressionPart, all: EntComputedModel[], path: Set<string>): Inner[] {
  const members = source.members.map((m) => ({ id: m.name, name: m.name, rawExpression: m.body }));
  // What is linked and is not a member is a computed
  const computeds = [...new Set(source.links.map((l) => l.id))].filter((id) => !members.some((m) => m.id === id));
  return [...members, ...computeds.flatMap((id) => {
    const found = all.find((c) => resultKey(c.entity, c.member) === id);
    return found && !path.has(id) ? [{ id, name: `${shortName(found.entity)}.${found.member}`, rawExpression: found.rawExpression }] : [];
  })];
}

// What is open, each as the way to it from the top: the panel and the full screen show the same
interface Opened { keys: string[]; toggle: (key: string) => void }

// An expression, and under it what was opened by clicking its name
function Part({ source, all, path, at, opened, large }:
  { source: ExpressionPart; all: EntComputedModel[]; path: Set<string>; at: string; opened: Opened; large?: boolean }) {
  const items = innerOf(source, all, path);
  const keyOf = (id: string) => `${at}/${id}`;
  const links = source.links
    .filter((l) => items.some((i) => i.id === l.id))
    .map((l) => ({ ...l, open: opened.keys.includes(keyOf(l.id)) }));
  const toggle = (id: string) => opened.toggle(keyOf(id));
  // In the order they were opened
  const open = opened.keys.map((key) => items.find((i) => keyOf(i.id) === key)).filter((i) => !!i);

  return (
    <Box>
      <Code text={source.text} large={large} links={links} onToggle={toggle} />
      {open.map((item) => (
        <Box key={item.id} sx={{ ml: 0.75, pl: 1.25, borderLeft: "2px solid #e0e0e0", mt: 0.5 }}>
          <Stack direction="row" alignItems="center" spacing={1} sx={{ cursor: "pointer", py: 0.25, "&:hover": { bgcolor: "#f0f4f8" } }}
            title="Close" onClick={() => toggle(item.id)}>
            <Typography variant="body2" fontFamily="monospace" fontWeight={700} noWrap flexGrow={1} title={item.name}>{item.name}</Typography>
            <CloseIcon sx={{ fontSize: 14, color: "text.secondary" }} />
          </Stack>
          <Part source={item.rawExpression} all={all} path={new Set([...path, item.id])} at={keyOf(item.id)} opened={opened}
            large={large} />
        </Box>
      ))}
    </Box>
  );
}

// A computed's expression before the expression modifiers, opening what it uses on demand
export function ExpressionView({ expression, computed, title }: { expression?: string; computed?: EntComputedModel; title: string }) {
  const [expandedMethods, setExpandedMethods] = useState(false);
  const [large, setLarge] = useState(false);
  const [openKeys, setOpenKeys] = useState<string[]>([]);
  const opened: Opened = {
    keys: openKeys,
    toggle: (key) => setOpenKeys((keys) => keys.includes(key) ? keys.filter((k) => k !== key) : [...keys, key]),
  };
  const all = useQuery(["computeds"], () => apiFetch<EntComputedModel[]>(`/computeds`)).data ?? [];

  const full = computed?.expression ?? expression ?? "";
  const key = computed && resultKey(computed.entity, computed.member);
  // Only the list of computeds says which members can be opened
  const listed = all.find((c) => resultKey(c.entity, c.member) === key);
  const source: ExpressionPart = (listed ?? computed)?.rawExpression ?? { text: full, members: [], links: [] };
  const path = new Set(key ? [key] : []);

  const actions = (
    <>
      {computed && (
        <ToggleButtonGroup size="small" exclusive value={expandedMethods} sx={{ mr: 0.5 }}
          onChange={(_, value: boolean | null) => value !== null && setExpandedMethods(value)}>
          <ToggleButton value={false} title="Before the expression modifiers" sx={{ py: 0, textTransform: "none" }}>Original</ToggleButton>
          <ToggleButton value={true} title="As AutoCompute runs it, after its expression modifiers: methods are replaced by their contents, among other rewrites"
            sx={{ py: 0, textTransform: "none" }}>Modified</ToggleButton>
        </ToggleButtonGroup>
      )}
      <IconAction title="Copy" onClick={() => void navigator.clipboard.writeText(expandedMethods ? full : source.text)}><ContentCopyIcon /></IconAction>
    </>
  );

  const content = (large: boolean) => expandedMethods
    ? <Code text={full} large={large} />
    : <Part source={source} all={all} path={path} at={key ?? title} opened={opened} large={large} />;

  return (
    <Box>
      <Stack direction="row" alignItems="center">
        <Typography variant="subtitle2" flexGrow={1}>Expression</Typography>
        {actions}
        <IconAction title="Open full screen" onClick={() => setLarge(true)}><OpenInFullIcon /></IconAction>
      </Stack>
      {content(false)}
      <Dialog open={large} onClose={() => setLarge(false)} maxWidth="lg" fullWidth>
        <DialogTitle>
          <Stack direction="row" alignItems="center">
            <Box flexGrow={1}>{title}</Box>
            {actions}
            <IconAction title="Close" onClick={() => setLarge(false)}><CloseIcon /></IconAction>
          </Stack>
        </DialogTitle>
        <DialogContent>{content(true)}</DialogContent>
      </Dialog>
    </Box>
  );
}
