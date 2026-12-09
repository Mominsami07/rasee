<script setup lang="ts">
/**
 * The app shell (design-tracking.md 2, 4.5): a sidebar and the main area.
 *
 * - >= 768px: the SideNav on the left (labelled at >= 1280px, an icon rail below, or collapsed
 *   by the user's choice), the page content on the right.
 * - < 768px: a top bar with the brand and the theme, a bottom tab bar with the five main
 *   items, and the content in between.
 */
import { computed, onMounted } from 'vue'
import { storeToRefs } from 'pinia'
import {
  CalendarDays,
  Feather,
  Home,
  ListChecks,
  Mail,
  Sparkles,
} from 'lucide-vue-next'
import { RouterLink } from 'vue-router'
import SideNav from '../components/shell/SideNav.vue'
import SideNavFooter from '../components/shell/SideNavFooter.vue'
import ThemeSwitch from '../components/shell/ThemeSwitch.vue'
import Toast from '../ui/Toast.vue'
import { useShellStore } from '../stores/shell'
import { useSyncStore } from '../stores/sync'

const shell = useShellStore()
const sync = useSyncStore()
const { collapsed, overdue, importantMail } = storeToRefs(shell)

/** True when the sidebar shows as an icon rail: the user's collapse choice. */
const rail = computed(() => collapsed.value)

const tabs = computed(() => [
  { to: '/dashboard', label: 'Dashboard', icon: Home, badge: 0 },
  { to: '/tasks', label: 'Tasks', icon: ListChecks, badge: overdue.value },
  { to: '/assistant', label: 'Assistant', icon: Sparkles, badge: 0 },
  { to: '/email', label: 'Email', icon: Mail, badge: importantMail.value },
  { to: '/calendar', label: 'Calendar', icon: CalendarDays, badge: 0 },
])

onMounted(() => {
  void shell.refreshBadges()
  // The window gaining focus refetches what a stale domain marked (section 5).
  window.addEventListener('focus', () => {
    if (Object.values(sync.stale).some(Boolean)) {
      void shell.refreshBadges()
    }
  })
})
</script>

<template>
  <div class="flex min-h-screen bg-bg text-ink">
    <aside
      class="sticky top-0 hidden h-screen shrink-0 border-r border-line md:block"
      aria-label="Sidebar"
    >
      <div class="flex h-full flex-col">
        <SideNav :rail="rail" @toggle="shell.toggleCollapsed()" />
        <div class="mt-auto">
          <SideNavFooter :rail="rail" />
        </div>
      </div>
    </aside>

    <div class="flex min-w-0 flex-1 flex-col">
      <header class="flex items-center justify-between gap-3 border-b border-line bg-nav px-4 py-3 md:hidden">
        <span class="flex min-w-0 items-center gap-2">
          <span
            class="flex h-8 w-8 shrink-0 items-center justify-center rounded-md bg-primary text-on-primary"
            aria-hidden="true"
          >
            <Feather :size="16" />
          </span>
          <span class="truncate text-[15px] font-extrabold tracking-[-0.01em]">Rasee</span>
        </span>
        <ThemeSwitch compact />
      </header>

      <main class="min-w-0 flex-1 px-4 py-6 pb-24 md:px-8 md:py-8 md:pb-8">
        <slot />
      </main>
    </div>

    <nav
      aria-label="Main navigation (mobile)"
      class="fixed inset-x-0 bottom-0 z-40 flex border-t border-line bg-nav px-2 py-1.5 md:hidden"
    >
      <RouterLink
        v-for="tab in tabs"
        :key="tab.to"
        :to="tab.to"
        class="relative flex flex-1 flex-col items-center gap-0.5 rounded-md py-1.5 text-[11px] font-semibold text-muted focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
        active-class="text-primary"
      >
        <component :is="tab.icon" :size="18" aria-hidden="true" />
        <span>{{ tab.label }}</span>
        <span
          v-if="tab.badge > 0"
          class="absolute right-1/4 top-0 inline-flex h-4 min-w-4 items-center justify-center rounded-pill bg-danger-soft px-1 text-[10px] font-bold leading-none text-danger"
          :aria-label="`${tab.badge} ${tab.label}`"
        >
          {{ tab.badge }}
        </span>
      </RouterLink>
    </nav>

    <Toast />
  </div>
</template>
