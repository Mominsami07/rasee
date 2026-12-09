import { useRouter } from 'vue-router'
import { useTasksStore } from '../stores/tasks'

/**
 * Returns to the task list keeping its query string.
 *
 * The list query lives in the URL, so the list view records its last full path in the store and
 * the form navigates back to it. When the form was opened directly (no list visited yet), the
 * default list is opened instead.
 */
export function useBackToTaskList(): () => void {
  const router = useRouter()
  const store = useTasksStore()

  return () => {
    void router.push(store.lastListPath ?? '/tasks')
  }
}
