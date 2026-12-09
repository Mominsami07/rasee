<script setup lang="ts">
/**
 * The Memory page at `/memory` (D-015): the notes the assistant keeps across conversations.
 *
 * - The warning stays at the top: these notes go to the AI with chats and daily plans.
 * - The add form and each inline edit show every field error at once (the server validates
 *   everything in one answer), and the three coded failures in plain words: a secret, a
 *   duplicate and the 100-note cap.
 * - The list is grouped by category (preference, person, routine, other), pinned first in each
 *   group; every note shows its source badge, pin/unpin, inline edit and a confirmed delete.
 *
 * Note text is data: it is interpolated only, never rendered as markup.
 */
import { computed, onMounted, reactive, ref } from 'vue'
import { useMemoryStore } from '../../stores/memory'
import {
  MEMORY_CATEGORIES,
  MEMORY_CATEGORY_LABELS,
  MEMORY_MAX_ITEMS,
  MEMORY_SOURCE_LABELS,
  MEMORY_TEXT_MAX_LENGTH,
  fieldMessages,
  memoryErrorMessage,
  memoryFieldErrors,
  type MemoryCategory,
  type MemoryItem,
} from '../../services/memoryApi'
import Card from '../../ui/Card.vue'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import Pill from '../../ui/Pill.vue'

const store = useMemoryStore()

/** The exact warning the Memory page always shows (D-015). */
const WARNING =
  'Saved notes are sent to the AI with your chats and daily plans. Do not save passwords or secrets.'

const form = reactive<{ text: string; category: MemoryCategory }>({
  text: '',
  category: 'preference',
})
const saving = ref(false)
const fieldErrors = ref<Record<string, string[]>>({})
const formError = ref<string | null>(null)
const textInput = ref<HTMLInputElement | null>(null)

const editingId = ref<string | null>(null)
const editForm = reactive<{ text: string; category: MemoryCategory }>({
  text: '',
  category: 'preference',
})
const editSaving = ref(false)
const editFieldErrors = ref<Record<string, string[]>>({})
const editFormError = ref<string | null>(null)

const confirmingDeleteId = ref<string | null>(null)
const deletingId = ref<string | null>(null)
const deleteError = ref<string | null>(null)

const countText = computed(() => `${store.count} of ${MEMORY_MAX_ITEMS} notes`)

/**
 * One field error as the page says it: the coded ones in plain words, the others without the
 * stable code prefix (`memory_secret: ...`).
 */
function displayMessage(message: string): string {
  if (message.startsWith('memory_secret')) {
    return 'This looks like a password or key. It was not saved.'
  }
  if (message.startsWith('memory_duplicate')) {
    return 'You already saved this note.'
  }
  if (message.startsWith('memory_limit')) {
    return `You have ${MEMORY_MAX_ITEMS} notes, the maximum. Delete one first.`
  }
  return fieldMessages([message])[0] ?? message
}

function messagesOf(errors: Record<string, string[]>, field: string): string[] {
  return (errors[field] ?? []).map(displayMessage)
}

/** Splits a failure into the field errors and the one message shown when there are none. */
function readFailure(caught: unknown): { fields: Record<string, string[]>; message: string | null } {
  const fields = memoryFieldErrors(caught)
  return {
    fields,
    message: Object.keys(fields).length > 0 ? null : memoryErrorMessage(caught),
  }
}

async function onCreate(): Promise<void> {
  if (saving.value) {
    return
  }
  saving.value = true
  fieldErrors.value = {}
  formError.value = null

  try {
    await store.create({
      text: form.text.trim(),
      category: form.category,
      pinned: false,
    })
    form.text = ''
    form.category = 'preference'
  } catch (caught) {
    const failure = readFailure(caught)
    fieldErrors.value = failure.fields
    formError.value = failure.message
    textInput.value?.focus()
  } finally {
    saving.value = false
  }
}

function startEdit(item: MemoryItem): void {
  editingId.value = item.id
  editForm.text = item.text
  editForm.category = item.category
  editFieldErrors.value = {}
  editFormError.value = null
  confirmingDeleteId.value = null
  deleteError.value = null
}

function cancelEdit(): void {
  editingId.value = null
  editFieldErrors.value = {}
  editFormError.value = null
}

async function onSaveEdit(): Promise<void> {
  if (editingId.value === null || editSaving.value) {
    return
  }
  editSaving.value = true
  editFieldErrors.value = {}
  editFormError.value = null

  try {
    await store.update(editingId.value, {
      text: editForm.text.trim(),
      category: editForm.category,
      pinned: false,
    })
    editingId.value = null
  } catch (caught) {
    const failure = readFailure(caught)
    editFieldErrors.value = failure.fields
    editFormError.value = failure.message
  } finally {
    editSaving.value = false
  }
}

async function onTogglePin(item: MemoryItem): Promise<void> {
  try {
    await store.setPinned(item.id, !item.pinned)
  } catch {
    // The store keeps the error under the operation key; the list stays as the server has it.
  }
}

function askDelete(id: string): void {
  confirmingDeleteId.value = id
  deleteError.value = null
}

async function onDelete(id: string): Promise<void> {
  if (deletingId.value !== null) {
    return
  }
  deletingId.value = id
  deleteError.value = null
  try {
    await store.remove(id)
    confirmingDeleteId.value = null
  } catch (caught) {
    deleteError.value = memoryErrorMessage(caught)
  } finally {
    deletingId.value = null
  }
}

onMounted(() => {
  void store.load()
})
</script>

<template>
  <section
    aria-labelledby="memory-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="memory-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="memory-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Memory
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted">
          Short notes about you that the assistant keeps across conversations.
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <Pill tone="neutral" data-testid="memory-count">{{ countText }}</Pill>
      </div>
    </header>

    <p
      class="mt-4 rounded-xl border border-warning bg-warning-soft p-4 text-sm font-medium text-warning"
      role="note"
      data-testid="memory-warning"
    >
      {{ WARNING }}
    </p>

    <ul
      v-if="store.loading && !store.loaded"
      class="mt-4 space-y-2"
      aria-hidden="true"
      data-testid="memory-loading"
    >
      <li
        v-for="index in 3"
        :key="index"
        class="animate-pulse rounded-xl border border-line bg-surface p-4 shadow-card"
        data-testid="memory-skeleton-row"
      >
        <div class="flex items-center gap-3">
          <span class="h-6 w-16 shrink-0 rounded-pill bg-surface-2" />
          <div class="min-w-0 flex-1 space-y-2">
            <span class="block h-3.5 w-1/2 rounded-pill bg-surface-2" />
            <span class="block h-3 w-1/3 rounded-pill bg-surface-2" />
          </div>
        </div>
      </li>
    </ul>

    <div
      v-else-if="store.error"
      class="mt-4 rounded-xl border border-danger bg-danger-soft p-4"
      role="alert"
      data-testid="memory-error"
    >
      <p class="text-sm font-medium text-danger">{{ store.error.message }}</p>
      <BaseButton
        variant="secondary"
        size="sm"
        class="mt-2"
        data-testid="memory-retry"
        @click="store.load()"
      >
        Retry
      </BaseButton>
    </div>

    <template v-else>
      <Card
        as="form"
        class="mt-4"
        aria-labelledby="memory-form-heading"
        @submit.prevent="onCreate"
      >
        <h2 id="memory-form-heading" class="text-lg font-bold tracking-[-0.01em] text-ink">
          Save a note
        </h2>

        <div class="mt-3 flex flex-wrap items-start gap-3">
          <div>
            <label for="memory-category" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
              Category
            </label>
            <select
              id="memory-category"
              v-model="form.category"
              class="mt-1.5 block h-9 rounded-md border bg-surface-2 px-3 text-sm text-ink transition-colors duration-150 ease-out focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
              :class="fieldErrors.category ? 'border-danger' : 'border-line'"
              :aria-invalid="fieldErrors.category ? 'true' : undefined"
              :aria-describedby="fieldErrors.category ? 'memory-category-error' : undefined"
              data-testid="memory-category"
            >
              <option v-for="category in MEMORY_CATEGORIES" :key="category" :value="category">
                {{ MEMORY_CATEGORY_LABELS[category] }}
              </option>
            </select>
          </div>

          <div class="min-w-0 flex-1 basis-64">
            <label for="memory-text" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
              Note
            </label>
            <input
              id="memory-text"
              ref="textInput"
              v-model="form.text"
              type="text"
              :maxlength="MEMORY_TEXT_MAX_LENGTH"
              class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink placeholder:text-muted transition-colors duration-150 ease-out focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
              :class="fieldErrors.text ? 'border-danger' : 'border-line'"
              :aria-invalid="fieldErrors.text ? 'true' : undefined"
              :aria-describedby="fieldErrors.text ? 'memory-text-error' : undefined"
              placeholder="For example: I prefer deep work before noon"
              data-testid="memory-text"
            />
            <p class="mt-1 text-xs font-medium text-muted" data-testid="memory-text-counter">
              {{ form.text.length }} / {{ MEMORY_TEXT_MAX_LENGTH }}
            </p>
          </div>

          <BaseButton
            type="submit"
            class="mt-6"
            :disabled="saving"
            data-testid="memory-submit"
          >
            {{ saving ? 'Saving…' : 'Save' }}
          </BaseButton>
        </div>

        <ul
          v-if="fieldErrors.text"
          id="memory-text-error"
          class="mt-2 text-sm text-danger"
          data-testid="memory-text-error"
        >
          <li v-for="(message, index) in messagesOf(fieldErrors, 'text')" :key="index">
            {{ message }}
          </li>
        </ul>
        <ul
          v-if="fieldErrors.category"
          id="memory-category-error"
          class="mt-2 text-sm text-danger"
          data-testid="memory-category-error"
        >
          <li v-for="(message, index) in messagesOf(fieldErrors, 'category')" :key="index">
            {{ message }}
          </li>
        </ul>
        <p
          v-if="formError"
          class="mt-2 text-sm text-danger"
          role="alert"
          data-testid="memory-form-error"
        >
          {{ formError }}
        </p>
      </Card>

      <EmptyState
        v-if="store.items.length === 0"
        class="mt-4"
        title="No saved notes yet."
        data-testid="memory-empty"
      />

      <div v-else class="mt-5 space-y-5" data-testid="memory-list">
        <section
          v-for="group in store.groups.filter((entry) => entry.items.length > 0)"
          :key="group.category"
          :aria-labelledby="`memory-group-${group.category}`"
          :data-testid="`memory-group-${group.category}`"
        >
          <h2
            :id="`memory-group-${group.category}`"
            class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
          >
            {{ MEMORY_CATEGORY_LABELS[group.category] }}
          </h2>

          <ul class="mt-2 space-y-2">
            <Card
              v-for="item in group.items"
              :key="item.id"
              as="li"
              padding="sm"
              :data-testid="`memory-item-${item.id}`"
            >
              <template v-if="editingId !== item.id">
                <div class="flex flex-wrap items-center gap-1.5">
                  <Pill
                    :tone="item.source === 'assistant' ? 'ai' : 'neutral'"
                    :data-testid="`memory-source-${item.id}`"
                  >
                    {{ MEMORY_SOURCE_LABELS[item.source] }}
                  </Pill>
                  <Pill
                    v-if="item.pinned"
                    tone="warning"
                    :data-testid="`memory-pinned-${item.id}`"
                  >
                    Pinned
                  </Pill>
                </div>

                <p
                  class="mt-2 min-w-0 break-words text-[15px] font-semibold leading-[22px] text-ink"
                  :data-testid="`memory-text-${item.id}`"
                >
                  {{ item.text }}
                </p>

                <div class="mt-3 flex flex-wrap gap-2">
                  <BaseButton
                    variant="secondary"
                    size="sm"
                    :aria-label="`${item.pinned ? 'Unpin' : 'Pin'} ${item.text}`"
                    :data-testid="`memory-pin-${item.id}`"
                    @click="onTogglePin(item)"
                  >
                    {{ item.pinned ? 'Unpin' : 'Pin' }}
                  </BaseButton>
                  <BaseButton
                    variant="secondary"
                    size="sm"
                    :aria-label="`Edit ${item.text}`"
                    :data-testid="`memory-edit-${item.id}`"
                    @click="startEdit(item)"
                  >
                    Edit
                  </BaseButton>
                  <BaseButton
                    variant="danger"
                    size="sm"
                    :aria-label="`Delete ${item.text}`"
                    :data-testid="`memory-delete-${item.id}`"
                    @click="askDelete(item.id)"
                  >
                    Delete
                  </BaseButton>
                </div>
              </template>

              <form v-else class="space-y-3" @submit.prevent="onSaveEdit">
                <div class="flex flex-wrap items-start gap-3">
                  <div>
                    <label
                      :for="`memory-edit-category-${item.id}`"
                      class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
                    >
                      Category
                    </label>
                    <select
                      :id="`memory-edit-category-${item.id}`"
                      v-model="editForm.category"
                      class="mt-1.5 block h-9 rounded-md border bg-surface-2 px-3 text-sm text-ink"
                      :class="editFieldErrors.category ? 'border-danger' : 'border-line'"
                      :data-testid="`memory-edit-category-${item.id}`"
                    >
                      <option v-for="category in MEMORY_CATEGORIES" :key="category" :value="category">
                        {{ MEMORY_CATEGORY_LABELS[category] }}
                      </option>
                    </select>
                  </div>
                  <div class="min-w-0 flex-1 basis-64">
                    <label
                      :for="`memory-edit-text-${item.id}`"
                      class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
                    >
                      Note
                    </label>
                    <input
                      :id="`memory-edit-text-${item.id}`"
                      v-model="editForm.text"
                      type="text"
                      :maxlength="MEMORY_TEXT_MAX_LENGTH"
                      class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink"
                      :class="editFieldErrors.text ? 'border-danger' : 'border-line'"
                      :data-testid="`memory-edit-text-${item.id}`"
                    />
                    <p class="mt-1 text-xs font-medium text-muted">
                      {{ editForm.text.length }} / {{ MEMORY_TEXT_MAX_LENGTH }}
                    </p>
                  </div>
                </div>

                <div class="flex flex-wrap gap-2">
                  <BaseButton
                    type="submit"
                    size="sm"
                    :disabled="editSaving"
                    :data-testid="`memory-edit-save-${item.id}`"
                  >
                    {{ editSaving ? 'Saving…' : 'Save' }}
                  </BaseButton>
                  <BaseButton
                    variant="secondary"
                    size="sm"
                    :data-testid="`memory-edit-cancel-${item.id}`"
                    @click="cancelEdit"
                  >
                    Cancel
                  </BaseButton>
                </div>

                <ul
                  v-if="editFieldErrors.text"
                  class="text-sm text-danger"
                  :data-testid="`memory-edit-text-error-${item.id}`"
                >
                  <li v-for="(message, index) in messagesOf(editFieldErrors, 'text')" :key="index">
                    {{ message }}
                  </li>
                </ul>
                <ul
                  v-if="editFieldErrors.category"
                  class="text-sm text-danger"
                  :data-testid="`memory-edit-category-error-${item.id}`"
                >
                  <li
                    v-for="(message, index) in messagesOf(editFieldErrors, 'category')"
                    :key="index"
                  >
                    {{ message }}
                  </li>
                </ul>
                <p
                  v-if="editFormError"
                  class="text-sm text-danger"
                  role="alert"
                  :data-testid="`memory-edit-error-${item.id}`"
                >
                  {{ editFormError }}
                </p>
              </form>

              <div
                v-if="confirmingDeleteId === item.id"
                class="mt-3 rounded-lg border border-danger bg-danger-soft p-3"
                :data-testid="`memory-delete-confirmation-${item.id}`"
              >
                <p class="text-sm font-medium text-danger">Delete this note?</p>
                <div class="mt-2 flex flex-wrap gap-2">
                  <BaseButton
                    variant="danger"
                    size="sm"
                    :disabled="deletingId === item.id"
                    :data-testid="`memory-delete-confirm-${item.id}`"
                    @click="onDelete(item.id)"
                  >
                    Yes
                  </BaseButton>
                  <BaseButton
                    variant="secondary"
                    size="sm"
                    :data-testid="`memory-delete-cancel-${item.id}`"
                    @click="confirmingDeleteId = null"
                  >
                    No
                  </BaseButton>
                </div>
                <p v-if="deleteError" class="mt-2 text-sm text-danger" role="alert">
                  {{ deleteError }}
                </p>
              </div>
            </Card>
          </ul>
        </section>
      </div>
    </template>
  </section>
</template>
