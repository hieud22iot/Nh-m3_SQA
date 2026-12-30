const PREFIX = 'platebid.react.';

export const keys = {
  auth: `${PREFIX}auth`,
  selectedAuction: `${PREFIX}selectedAuction`,
  createdAuctions: `${PREFIX}createdAuctions`,
  progress: `${PREFIX}progress`
};

export function readJson<T>(key: string, fallback: T): T {
  try {
    const value = localStorage.getItem(key);
    return value ? (JSON.parse(value) as T) : fallback;
  } catch {
    return fallback;
  }
}

export function writeJson<T>(key: string, value: T): void {
  localStorage.setItem(key, JSON.stringify(value));
}

export function removeItem(key: string): void {
  localStorage.removeItem(key);
}
