let explorerConfig: { basePath: string } | null = null;

// A host that wants an unauthenticated user sent to its login page answers 401 with a Location header
function redirectToLogin(response: Response): Promise<never> | null {
  const location = response.status === 401 ? response.headers.get('Location') : null;
  if (!location) return null;

  const url = new URL(location, window.location.origin);
  url.searchParams.set('returnUrl', window.location.pathname + window.location.search + window.location.hash);
  window.location.assign(url);

  // Never settles: the page is being left
  return new Promise<never>(() => {});
}

export async function loadConfig(): Promise<void> {
  const response = await fetch('./configuration.json');
  await redirectToLogin(response);
  explorerConfig = await response.json();
}

function getApiBase(): string {
  return explorerConfig?.basePath ?? "";
}

export async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const base = getApiBase();
  const url = `${base}/api${path}`;
  const response = await fetch(url, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...init?.headers,
    },
  });

  await redirectToLogin(response);

  if (!response.ok) {
    throw new Error(`API error: ${response.status} ${response.statusText}`);
  }

  return response.json();
}

export async function apiPost<T = void>(path: string, init?: RequestInit): Promise<T> {
  const base = getApiBase();
  const url = `${base}/api${path}`;
  const response = await fetch(url, {
    method: 'POST',
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...init?.headers,
    },
  });

  await redirectToLogin(response);

  if (!response.ok) {
    throw new Error(`API error: ${response.status} ${response.statusText}`);
  }

  const text = await response.text();
  return text ? JSON.parse(text) : (undefined as T);
}
