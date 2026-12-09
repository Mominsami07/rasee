/**
 * The navigation entries of the shell (design-tracking.md 2 and 4.6) and the active-path rule.
 *
 * The eight items are Dashboard, Tasks, Assistant, Email, Calendar, Memory, Google and System
 * status; the mobile tab bar shows the first five.
 */

/** True when `target` is the section of `current`: "/tasks/5/edit" is Tasks, "/" is only itself. */
export function isActivePath(current: string, target: string): boolean {
  if (target === '/') {
    return current === '/'
  }
  return current === target || current.startsWith(`${target}/`)
}
