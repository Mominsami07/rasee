import { reactive, readonly } from 'vue'

/** One short outcome message. `tone` picks the colour of the toast. */
export interface ToastMessage {
  id: number
  text: string
  tone: 'neutral' | 'success' | 'warning' | 'danger'
}

/** How long a toast stays (ms) unless dismissed. */
export const TOAST_DURATION_MS = 4000

const items = reactive<ToastMessage[]>([])
let nextId = 1
const timers = new Map<number, ReturnType<typeof setTimeout>>()

function dismiss(id: number): void {
  const index = items.findIndex((item) => item.id === id)
  if (index >= 0) {
    items.splice(index, 1)
  }
  const timer = timers.get(id)
  if (timer !== undefined) {
    clearTimeout(timer)
    timers.delete(id)
  }
}

/** Shows one toast and removes it after a while (or on dismiss). */
function show(
  text: string,
  tone: ToastMessage['tone'] = 'neutral',
  durationMs = TOAST_DURATION_MS,
): number {
  const id = nextId++
  items.push({ id, text, tone })
  if (durationMs > 0) {
    timers.set(
      id,
      setTimeout(() => dismiss(id), durationMs),
    )
  }
  return id
}

function clear(): void {
  for (const id of [...items.map((item) => item.id)]) {
    dismiss(id)
  }
}

/**
 * The tiny toast queue: one module-level list (one app, one user), rendered by <Toast>.
 * The text is plain data: it is rendered as text, never as markup.
 */
export function useToast() {
  return {
    toasts: readonly(items),
    show,
    dismiss,
    clear,
  }
}

/** Resets the queue (tests). */
export function resetToasts(): void {
  clear()
}
