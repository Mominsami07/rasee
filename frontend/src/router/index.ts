import { createRouter, createWebHistory, type RouteRecordRaw } from 'vue-router'
import SystemStatusView from '../views/SystemStatusView.vue'
import PlaceholderView from '../views/PlaceholderView.vue'
import TaskListView from '../views/tasks/TaskListView.vue'
import CategoriesView from '../views/tasks/CategoriesView.vue'
import AssistantView from '../views/assistant/AssistantView.vue'
import EmailView from '../views/email/EmailView.vue'
import EmailDetailView from '../views/email/EmailDetailView.vue'
import DraftsView from '../views/email/DraftsView.vue'
import GoogleSettingsView from '../views/settings/GoogleSettingsView.vue'
import CalendarView from '../views/calendar/CalendarView.vue'
import CalendarEventView from '../views/calendar/CalendarEventView.vue'
import CalendarProposalsView from '../views/calendar/CalendarProposalsView.vue'
import CalendarProposalView from '../views/calendar/CalendarProposalView.vue'
import DashboardView from '../views/dashboard/DashboardView.vue'
import MemoryView from '../views/memory/MemoryView.vue'

/** One module that still shows the placeholder page instead of its own view. */
export interface PlaceholderModule {
  path: string
  name: string
  title: string
}

/** Modules that are still placeholders: none, every module now has its view. */
export const placeholderModules: PlaceholderModule[] = []

const placeholderRoutes: RouteRecordRaw[] = placeholderModules.map((module) => ({
  path: module.path,
  name: module.name,
  component: PlaceholderView,
  props: { title: module.title },
}))

export const routes: RouteRecordRaw[] = [
  { path: '/', name: 'system-status', component: SystemStatusView },
  ...placeholderRoutes,
  // The dashboard: facts, the AI plan and the summary of one day (the URL holds ?date=).
  { path: '/dashboard', name: 'dashboard', component: DashboardView },
  // `/tasks/new` and `/tasks/categories` come before `/tasks/:id/edit`; the literal paths win anyway.
  // The form routes render the list view with the form modal over it (R-03).
  { path: '/tasks', name: 'tasks', component: TaskListView },
  { path: '/tasks/new', name: 'task-new', component: TaskListView },
  { path: '/tasks/categories', name: 'task-categories', component: CategoriesView },
  { path: '/tasks/:id/edit', name: 'task-edit', component: TaskListView },
  // The assistant, with or without an open conversation (deep link and reload work).
  { path: '/assistant', name: 'assistant', component: AssistantView },
  { path: '/assistant/:id', name: 'assistant-conversation', component: AssistantView },
  // Email: the list, the local drafts and one message (deep link and reload work).
  { path: '/email', name: 'email', component: EmailView },
  { path: '/email/drafts', name: 'email-drafts', component: DraftsView },
  { path: '/email/:id', name: 'email-message', component: EmailDetailView },
  // The Google connection page (the OAuth callback redirects here with ?result=).
  { path: '/settings/google', name: 'google-settings', component: GoogleSettingsView },
  // Calendar: day/week (the URL query holds view and date), one event and the proposals.
  { path: '/calendar', name: 'calendar', component: CalendarView },
  { path: '/calendar/events/:id', name: 'calendar-event', component: CalendarEventView },
  { path: '/calendar/proposals', name: 'calendar-proposals', component: CalendarProposalsView },
  { path: '/calendar/proposals/:id', name: 'calendar-proposal', component: CalendarProposalView },
  // Memory: the saved notes, with the warning that they go to the AI.
  { path: '/memory', name: 'memory', component: MemoryView },
]

export function createAppRouter(history = createWebHistory()) {
  return createRouter({ history, routes })
}

export default createAppRouter
