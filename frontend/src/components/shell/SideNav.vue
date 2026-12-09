<script setup lang="ts">
/**
 * The sidebar navigation (design-tracking.md 2, 4.5, 4.6).
 *
 * - Labelled at >= 1280px (232px wide) unless collapsed; an icon rail below that (80px, 64px
 *   under 1024px) or when collapsed. In rail mode the label becomes the tooltip and the
 *   aria-label of the item.
 * - The active item is tinted primary-soft with primary text. The active state is computed from
 *   the current path: a section stays active on its sub-pages (/tasks/5/edit highlights Tasks),
 *   and the root item (/ System status) is active only on "/".
 * - Badges: the overdue task count and the important mail count (hidden at 0).
 */
import { computed } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import {
  Activity,
  BookMarked,
  CalendarDays,
  Feather,
  Home,
  ListChecks,
  Mail,
  PanelLeftClose,
  Sparkles,
  type LucideIcon,
} from 'lucide-vue-next'
import GoogleMark from './GoogleMark.vue'
import { isActivePath } from './navPaths'
import IconButton from '../../ui/IconButton.vue'
import { useShellStore } from '../../stores/shell'

export interface NavItemDefinition {
  key: string
  to: string
  label: string
  icon?: LucideIcon
}

const props = withDefaults(
  defineProps<{
    /** Icon rail (narrow viewport or the collapsed setting). */
    rail: boolean
    /** Hide the collapse toggle. */
    showToggle?: boolean
  }>(),
  { showToggle: true },
)

const emit = defineEmits<{ toggle: [] }>()

const shell = useShellStore()
const route = useRoute()

const items: NavItemDefinition[] = [
  { key: 'dashboard', to: '/dashboard', label: 'Dashboard', icon: Home },
  { key: 'tasks', to: '/tasks', label: 'Tasks', icon: ListChecks },
  { key: 'assistant', to: '/assistant', label: 'Assistant', icon: Sparkles },
  { key: 'email', to: '/email', label: 'Email', icon: Mail },
  { key: 'calendar', to: '/calendar', label: 'Calendar', icon: CalendarDays },
  { key: 'memory', to: '/memory', label: 'Memory', icon: BookMarked },
  { key: 'google', to: '/settings/google', label: 'Google' },
  { key: 'status', to: '/', label: 'System status', icon: Activity },
]

/** The active section of a path: "/tasks/5/edit" is Tasks, "/" is only System status. */
function isActive(item: NavItemDefinition): boolean {
  return isActivePath(route.path, item.to)
}

function badgeOf(key: string): number {
  if (key === 'tasks') return shell.overdue
  if (key === 'email') return shell.importantMail
  return 0
}

function badgeLabel(key: string, count: number): string | null {
  if (key === 'tasks') return `${count} overdue`
  if (key === 'email') return `${count} important`
  return null
}

const shellClasses = computed(() =>
  props.rail
    ? 'w-20 max-[1023px]:w-16 items-center px-2'
    : 'w-[232px] items-stretch px-3 max-[1279px]:w-20 max-[1279px]:items-center max-[1279px]:px-2 max-[1023px]:w-16',
)

const itemClasses = computed(() =>
  props.rail
    ? 'h-11 w-11 justify-center'
    : 'h-10 justify-start px-2.5 max-[1279px]:h-11 max-[1279px]:w-11 max-[1279px]:justify-center',
)

const labelClasses = computed(() => (props.rail ? 'sr-only' : 'max-[1279px]:sr-only'))
</script>

<template>
  <div class="flex h-full flex-col gap-6 bg-nav py-4" :class="shellClasses" data-testid="side-nav">
    <div
      class="flex items-center gap-2.5 px-1"
      :class="rail ? 'justify-center px-0' : 'max-[1279px]:justify-center max-[1279px]:px-0'"
    >
      <span
        class="flex h-9 w-9 shrink-0 items-center justify-center rounded-md bg-primary text-on-primary"
        aria-hidden="true"
        data-testid="brand-logo"
      >
        <Feather :size="18" />
      </span>
      <span v-if="!rail" class="min-w-0 max-[1279px]:hidden" data-testid="brand-text">
        <span class="block text-[15px] font-extrabold leading-5 tracking-[-0.01em] text-ink">Rasee</span>
        <span class="block text-[11px] font-medium leading-4 text-muted">Personal agent</span>
      </span>
    </div>

    <nav aria-label="Main navigation" class="min-h-0 flex-1 overflow-y-auto">
      <ul class="flex flex-col gap-1">
        <li v-for="item in items" :key="item.key">
          <RouterLink
            :to="item.to"
            :aria-label="rail ? item.label : undefined"
            :title="rail ? item.label : undefined"
            :aria-current="isActive(item) ? 'page' : undefined"
            class="relative flex items-center gap-2.5 rounded-md text-sm font-semibold transition-colors duration-150 ease-out hover:bg-surface-2 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
            :class="[
              itemClasses,
              isActive(item) ? 'bg-primary-soft text-primary' : 'text-muted',
            ]"
            :data-nav="item.key"
          >
            <GoogleMark v-if="item.key === 'google'" class="shrink-0" />
            <component
              :is="item.icon"
              v-else-if="item.icon"
              :size="18"
              aria-hidden="true"
              class="shrink-0"
            />
            <span :class="labelClasses" class="min-w-0 truncate">{{ item.label }}</span>
            <span
              v-if="badgeOf(item.key) > 0"
              class="absolute -right-1 -top-1 ml-0 inline-flex h-5 min-w-5 items-center justify-center rounded-pill bg-danger-soft px-1.5 text-[11px] font-bold leading-none text-danger"
              :class="rail ? '' : 'max-[1279px]:-right-1 max-[1279px]:-top-1'"
              :aria-label="badgeLabel(item.key, badgeOf(item.key)) ?? undefined"
              :data-badge="item.key"
            >
              {{ badgeOf(item.key) }}
            </span>
          </RouterLink>
        </li>
      </ul>
    </nav>

    <div
      v-if="showToggle"
      class="flex px-1"
      :class="rail ? 'justify-center px-0' : 'max-[1279px]:justify-center max-[1279px]:px-0'"
    >
      <IconButton
        :label="rail ? 'Expand navigation' : 'Collapse navigation'"
        size="sm"
        :active="rail"
        @click="emit('toggle')"
      >
        <PanelLeftClose :size="16" aria-hidden="true" />
      </IconButton>
    </div>
  </div>
</template>
