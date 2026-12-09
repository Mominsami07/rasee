/**
 * Small, guarded access to `localStorage` for the UI settings.
 *
 * A browser with storage disabled (private mode, a full quota) must not break the app: a read
 * gives null and a write is silently skipped.
 */

export function readStoredString(key: string): string | null {
  try {
    if (typeof localStorage === 'undefined') {
      return null
    }
    return localStorage.getItem(key)
  } catch {
    return null
  }
}

export function writeStoredString(key: string, value: string | null): void {
  try {
    if (typeof localStorage === 'undefined') {
      return
    }
    if (value === null) {
      localStorage.removeItem(key)
    } else {
      localStorage.setItem(key, value)
    }
  } catch {
    // Storage unavailable: the setting simply does not persist.
  }
}
