import { useSyncExternalStore } from "react";
import { apiPost } from "./api";
import type { ConsistencyCheckPageModel, EntComputedModel } from "./models";

export const PAGE_SIZE = 2000;

// Last consistency result of each computed, kept for this browser tab only: data changes, so it does not age well
export interface StoredResult {
  checked: number;
  inconsistent: number;
  at: number;
  since?: string;
  error?: string;
}

// A check as it goes: it continues whatever is on screen
interface Check {
  status: "running" | "paused" | "done" | "error";
  checked: number;
  inconsistent: number;
  since?: string;
  pageToken: string | null;
  at?: number;
  error?: string;
}

const storageKey = "autocompute:results";
export const resultKey = (entity: string, member: string) => `${entity}.${member}`;

interface Checks {
  // Made since the page was loaded, one for each computed
  checks: Record<string, Check>;
  // The last finished one of each in the period of the page
  results: Record<string, StoredResult>;
}

let state: Checks = { checks: {}, results: JSON.parse(sessionStorage.getItem(storageKey) ?? "{}") };
const listeners = new Set<() => void>();
// Which request to check is the current one of each computed: an older one gives up
const current = new Map<string, { pause: boolean }>();

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => void listeners.delete(listener);
}

function update(next: Partial<Checks>) {
  state = { ...state, ...next };
  if (next.results) sessionStorage.setItem(storageKey, JSON.stringify(state.results));
  listeners.forEach((listener) => listener());
}

export const useCheckStore = () => useSyncExternalStore(subscribe, () => state);

// The check of a computed in a period: the one going on, or else the last finished one
export function checkOf({ checks, results }: Checks, key: string, since: string | undefined): Check | undefined {
  if (checks[key] && checks[key].since === since) return checks[key];
  const last = results[key];
  return last && last.since === since ? { ...last, status: last.error ? "error" : "done", pageToken: null } : undefined;
}

// Checks page by page until the end, a pause or a failure. Shared ones are what the whole page shows
export async function runCheck(key: string, { entity, member, since, shared, resume }:
  { entity: string; member: string; since: string | undefined; shared: boolean; resume?: boolean }): Promise<Check | undefined> {
  const request = { pause: false };
  current.set(key, request);
  const set = (check: Check) => update({ checks: { ...state.checks, [key]: check } });

  const from = resume ? state.checks[key] : undefined;
  let check: Check = from?.pageToken
    ? { ...from, status: "running", error: undefined }
    : { status: "running", checked: 0, inconsistent: 0, since, pageToken: null };
  set(check);
  try {
    do {
      const page = await apiPost<ConsistencyCheckPageModel>(`/ents/${entity}/members/${member}/consistency/check-page`, {
        body: JSON.stringify({ since, pageToken: check.pageToken, pageSize: PAGE_SIZE }),
      });
      if (current.get(key) !== request) return;
      check = {
        ...check,
        checked: check.checked + page.checkedCount,
        inconsistent: check.inconsistent + page.inconsistentCount,
        pageToken: page.nextPageToken,
      };
      set(check);
    } while (check.pageToken && !request.pause);
    check = { ...check, status: check.pageToken ? "paused" : "done", at: Date.now() };
  } catch (e) {
    if (current.get(key) !== request) return;
    check = { ...check, status: "error", at: Date.now(), error: (e as Error).message };
  }

  set(check);
  // A paused check is partial, so it does not replace the last full one
  if (shared && check.status !== "paused") {
    const { checked, inconsistent, error } = check;
    update({ results: { ...state.results, [key]: { checked, inconsistent, since, at: check.at!, error } } });
  }
  return check;
}

export function pauseCheck(key: string) {
  const request = current.get(key);
  if (request) request.pause = true;
}

export function discardCheck(key: string) {
  current.delete(key);
  const { [key]: _, ...checks } = state.checks;
  update({ checks });
}

// What is read only through relationships that do not load: a change there updates just what is already loaded
export function loadedOnly({ allEntitiesDependencies, loadedEntitiesDependencies }: Pick<EntComputedModel, "allEntitiesDependencies" | "loadedEntitiesDependencies">) {
  const all = new Set(allEntitiesDependencies?.map((d) => resultKey(d.entityName, d.memberName)));
  return new Set(loadedEntitiesDependencies?.map((d) => resultKey(d.entityName, d.memberName)).filter((key) => !all.has(key)));
}
