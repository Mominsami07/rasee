<script setup lang="ts">
/**
 * The inbox at `/email` (design-tracking.md 3 R-06): the list, the search box, the label
 * switch and "Load more".
 *
 * The list is metadata only (sender, subject, snippet, date, unread, importance); the body is
 * read on the detail page. Every email text is rendered as text, never as markup.
 */
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useEmailStore, type EmailLabel } from '../../stores/email'
import { formatDate, importanceLabel, importanceTone, senderText } from '../../email/emailView'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import FilterPill from '../../ui/FilterPill.vue'
import Pill from '../../ui/Pill.vue'
import SearchInput from '../../ui/SearchInput.vue'

const store = useEmailStore()
const {
  items,
  query,
  label,
  loading,
  loadingMore,
  error,
  loaded,
  mode,
  googleStatus,
  needsReconnect,
  needsGoogle,
  hasMore,
} = storeToRefs(store)

const isFake = computed(() => mode.value === 'fake' || googleStatus.value?.mode === 'fake')

const labels: { value: EmailLabel; text: string }[] = [
  { value: 'INBOX', text: 'Inbox' },
  { value: 'SENT', text: 'Sent' },
]

/** What the search field shows: the typed text, until a search replaces the stored query. */
const searchText = ref(query.value)

const subLine = computed(() => {
  if (loading.value) return 'Loading email…'
  if (error.value) return 'The mailbox could not be loaded.'
  const count = items.value.length
  if (count === 0) return loaded.value ? 'No email here.' : ' '
  return `${count} message${count === 1 ? '' : 's'} · ${label.value === 'SENT' ? 'Sent' : 'Inbox'}`
})

const listStatus = computed(() => {
  if (loading.value) return 'Loading email…'
  if (error.value) return 'The mailbox could not be loaded.'
  if (items.value.length === 0) return loaded.value ? 'No email here.' : ''
  return `${items.value.length} message${items.value.length === 1 ? '' : 's'} shown.`
})

function onSearch(event: Event): void {
  const value = (event.target as HTMLInputElement).value
  searchText.value = value
  void store.search(value)
}

function onSearchClear(): void {
  searchText.value = ''
  if (query.value !== '') {
    void store.search('')
  }
}

function onLabel(label_value: EmailLabel): void {
  if (label_value !== label.value) {
    void store.setLabel(label_value)
  }
}

function retry(): void {
  void store.loadMessages()
}

onMounted(() => {
  void store.loadMessages()
  // The banner and the reconnect call to action come from the connection status.
  void store.loadGoogleStatus()
})
</script>

<template>
  <section
    aria-labelledby="email-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="email-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="email-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Email
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted" data-testid="email-subline">
          {{ subLine }}
        </p>
      </div>
      <div class="flex shrink-0 flex-wrap items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/email/drafts" data-testid="drafts-link">
          Drafts
        </BaseButton>
        <BaseButton variant="secondary" size="sm" to="/settings/google" data-testid="google-settings-link">
          Google connection
        </BaseButton>
      </div>
    </header>

    <p
      v-if="isFake"
      class="mt-3 rounded-xl border border-line bg-surface-2 px-4 py-2 text-sm font-medium text-ink"
      data-testid="fake-banner"
    >
      Demo mailbox: synthetic messages
    </p>

    <div
      v-if="needsGoogle || needsReconnect"
      class="mt-3 rounded-xl border border-warning bg-warning-soft p-4 text-sm text-warning"
      data-testid="connect-cta"
    >
      <p class="font-semibold">
        {{ needsReconnect ? 'Google needs a new connection.' : 'Google is not connected.' }}
      </p>
      <p v-if="needsReconnect && googleStatus?.reconnectReason" class="mt-1">
        {{ googleStatus.reconnectReason }}
      </p>
      <RouterLink to="/settings/google" class="mt-2 inline-block font-semibold underline">
        Connect Google
      </RouterLink>
    </div>

    <div
      class="mt-5 rounded-xl border border-line bg-surface p-5 shadow-card"
      role="search"
      aria-label="Search email"
      data-testid="email-filter-bar"
    >
      <div class="flex flex-wrap items-end gap-x-6 gap-y-3">
        <div class="min-w-0 flex-1 basis-64">
          <label
            for="email-search"
            class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
          >
            Search
          </label>
          <SearchInput
            id="email-search"
            :model-value="searchText"
            label="Search email"
            placeholder="Gmail search, for example from:ada@example.com"
            class="mt-1.5"
            @update:model-value="searchText = $event"
            @change="onSearch"
            @clear="onSearchClear"
          />
        </div>
        <fieldset class="min-w-0">
          <legend class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">Label</legend>
          <div class="mt-1.5 flex flex-wrap gap-1.5" role="group" aria-label="Label">
            <FilterPill
              v-for="option in labels"
              :key="option.value"
              :active="label === option.value"
              :data-testid="`label-${option.value}`"
              @click="onLabel(option.value)"
            >
              {{ option.text }}
            </FilterPill>
          </div>
        </fieldset>
      </div>
    </div>

    <p class="mt-4 text-sm text-muted" role="status" aria-live="polite" data-testid="email-status">
      {{ listStatus }}
    </p>

    <ul
      v-if="loading && items.length === 0"
      class="mt-2 space-y-2"
      aria-hidden="true"
      data-testid="email-loading"
    >
      <li
        v-for="index in 4"
        :key="index"
        class="animate-pulse rounded-xl border border-line bg-surface p-4 shadow-card"
        data-testid="email-skeleton-row"
      >
        <div class="flex items-center gap-3">
          <span class="h-5 w-5 shrink-0 rounded-pill bg-surface-2" />
          <div class="min-w-0 flex-1 space-y-2">
            <span class="block h-3.5 w-1/3 rounded-pill bg-surface-2" />
            <span class="block h-3 w-2/3 rounded-pill bg-surface-2" />
          </div>
          <span class="h-6 w-20 rounded-pill bg-surface-2" />
        </div>
      </li>
    </ul>

    <div
      v-else-if="error"
      class="mt-2 rounded-xl border border-danger bg-danger-soft p-4"
      role="alert"
      data-testid="email-error"
    >
      <p class="text-sm font-medium text-danger">{{ error.message }}</p>
      <BaseButton variant="secondary" size="sm" class="mt-2" data-testid="email-retry" @click="retry">
        Retry
      </BaseButton>
    </div>

    <EmptyState
      v-else-if="loaded && items.length === 0"
      class="mt-2"
      title="No email matches this search and label."
      description="Try another search, or switch between Inbox and Sent."
      data-testid="email-empty"
    />

    <ul v-else class="mt-2 space-y-2" data-testid="email-list">
      <li v-for="item in items" :key="item.id" :data-testid="`email-item-${item.id}`">
        <RouterLink
          :to="`/email/${item.id}`"
          class="block rounded-xl border border-line bg-surface p-4 text-ink shadow-card transition-colors duration-150 ease-out hover:bg-surface-2"
          :class="{ 'font-semibold': item.unread }"
        >
          <div class="flex flex-wrap items-center gap-1.5">
            <Pill v-if="item.unread" tone="info" data-testid="unread-mark">Unread</Pill>
            <Pill :tone="importanceTone(item.importance)" data-testid="importance-badge">
              {{ importanceLabel(item.importance) }}
            </Pill>
            <span class="ml-auto shrink-0 text-xs font-medium text-muted" data-testid="email-date">
              {{ formatDate(item.date) }}
            </span>
          </div>
          <p class="mt-2 min-w-0 truncate text-sm font-medium text-ink" data-testid="email-sender">
            {{ senderText(item.from) }}
          </p>
          <p class="min-w-0 break-words text-[15px] font-semibold leading-[22px]" data-testid="email-subject">
            {{ item.subject || '(no subject)' }}
          </p>
          <p class="mt-0.5 min-w-0 truncate text-xs font-normal text-muted" data-testid="email-snippet">
            {{ item.snippet }}
          </p>
        </RouterLink>
      </li>
    </ul>

    <div v-if="hasMore" class="mt-3">
      <BaseButton
        variant="secondary"
        size="sm"
        :disabled="loadingMore"
        data-testid="load-more"
        @click="store.loadMore()"
      >
        {{ loadingMore ? 'Loading more…' : 'Load more' }}
      </BaseButton>
    </div>
  </section>
</template>
