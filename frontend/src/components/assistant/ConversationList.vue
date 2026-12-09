<script setup lang="ts">
/**
 * The conversation drawer (design-tracking.md 3 R-05, image 6): the "Conversations" card with
 * its "+ New" pill, one ThreadItem per conversation (newest first) and the model line at the
 * bottom.
 *
 * A ThreadItem shows the title cut with an ellipsis (the full title in its `title` attribute),
 * an active tint for the open one, and a trash icon button. Deleting asks first (the first
 * click only opens the confirmation); the parent does the delete.
 */
import { computed, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { Trash2 } from 'lucide-vue-next'
import type { ConversationSummary } from '../../services/assistantApi'
import BaseButton from '../../ui/BaseButton.vue'
import IconButton from '../../ui/IconButton.vue'

const props = defineProps<{
  conversations: ConversationSummary[]
  /** Id of the open conversation (highlighted). */
  currentId: string | null
  loading?: boolean
  errorMessage?: string | null
  /** True while a conversation is created (the button is disabled). */
  creating?: boolean
  /** The model name shown at the bottom of the drawer. */
  model?: string | null
}>()

const emit = defineEmits<{ create: []; delete: [id: string]; retry: [] }>()

/** The conversation whose deletion is being confirmed. */
const confirmingId = ref<string | null>(null)
const deletingId = ref<string | null>(null)

function askDelete(id: string): void {
  confirmingId.value = id
}

function cancelDelete(): void {
  confirmingId.value = null
}

async function confirmDelete(id: string): Promise<void> {
  deletingId.value = id
  try {
    emit('delete', id)
  } finally {
    confirmingId.value = null
    deletingId.value = null
  }
}

function titleOf(conversation: ConversationSummary): string {
  return conversation.title.trim() === '' ? 'New conversation' : conversation.title
}

/** The list is the "newest changed first" order of the API, kept even for an optimistic insert. */
const sorted = computed<ConversationSummary[]>(() =>
  [...props.conversations].sort((left, right) => right.updatedAtUtc.localeCompare(left.updatedAtUtc)),
)
</script>

<template>
  <aside
    class="flex min-w-0 flex-col rounded-xl border border-line bg-surface shadow-card"
    aria-labelledby="conversations-heading"
    data-testid="conversation-drawer"
  >
    <div class="flex items-center justify-between gap-2 px-4 pb-2 pt-4">
      <h2 id="conversations-heading" class="text-[18px] font-bold tracking-[-0.01em] text-ink">
        Conversations
      </h2>
      <BaseButton
        size="sm"
        :disabled="creating"
        data-testid="new-conversation"
        @click="emit('create')"
      >
        + New
      </BaseButton>
    </div>

    <div v-if="loading" class="px-4 py-3 text-sm text-muted" data-testid="conversations-loading">
      Loading…
    </div>

    <div v-else-if="errorMessage" class="px-4 py-3 text-sm" role="alert" data-testid="conversations-error">
      <p class="text-danger">{{ errorMessage }}</p>
      <BaseButton size="sm" variant="secondary" class="mt-2" @click="emit('retry')">
        Retry
      </BaseButton>
    </div>

    <p v-else-if="conversations.length === 0" class="px-4 py-3 text-sm text-muted" data-testid="conversations-empty">
      No conversations yet.
    </p>

    <ul
      v-else
      class="min-h-0 max-h-64 flex-1 space-y-1 overflow-y-auto px-2 pb-2 lg:max-h-[60vh]"
      data-testid="conversation-list"
    >
      <li
        v-for="conversation in sorted"
        :key="conversation.id"
        class="min-w-0"
        :data-testid="`conversation-${conversation.id}`"
      >
        <div class="flex min-w-0 items-center gap-1">
          <RouterLink
            :to="`/assistant/${conversation.id}`"
            class="min-w-0 flex-1 truncate rounded-md px-2 py-1.5 text-sm transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
            :class="
              conversation.id === currentId
                ? 'bg-primary-soft font-semibold text-primary'
                : 'text-ink'
            "
            :title="titleOf(conversation)"
            :aria-current="conversation.id === currentId ? 'page' : undefined"
            data-testid="thread-item"
          >
            {{ titleOf(conversation) }}
          </RouterLink>
          <IconButton
            size="sm"
            tone="danger"
            :label="`Delete conversation ${titleOf(conversation)}`"
            data-testid="delete-conversation"
            @click="askDelete(conversation.id)"
          >
            <Trash2 :size="14" aria-hidden="true" />
          </IconButton>
        </div>

        <div
          v-if="confirmingId === conversation.id"
          class="mx-1 mb-1 mt-1 rounded-md border border-danger bg-danger-soft p-2 text-xs"
          data-testid="delete-confirmation"
          role="alertdialog"
          aria-labelledby="delete-question"
        >
          <p id="delete-question" class="text-danger">
            Delete "{{ titleOf(conversation) }}" and all its messages?
          </p>
          <div class="mt-2 flex gap-2">
            <BaseButton
              size="sm"
              variant="danger"
              :disabled="deletingId === conversation.id"
              data-testid="delete-confirm"
              @click="confirmDelete(conversation.id)"
            >
              Delete
            </BaseButton>
            <BaseButton size="sm" variant="secondary" data-testid="delete-cancel" @click="cancelDelete">
              Cancel
            </BaseButton>
          </div>
        </div>
      </li>
    </ul>

    <p
      v-if="model"
      class="mt-auto border-t border-line px-4 py-3 text-xs font-medium text-muted"
      data-testid="assistant-model"
    >
      Model: <span class="font-mono">{{ model }}</span>
    </p>
  </aside>
</template>
