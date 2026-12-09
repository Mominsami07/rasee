<script setup lang="ts">
/**
 * Categories at `/tasks/categories` (design-tracking.md R-06): list, create, rename/recolor
 * and delete, restyled with the UI kit.
 *
 * Deleting a category is confirmed first and leaves its tasks uncategorized (the API's FK is
 * ON DELETE SET NULL). The duplicate-name error comes back as a `name` field error, and every
 * field error of one answer is shown at once.
 *
 * The category name is user text: it is interpolated only, never rendered as markup.
 */
import { computed, onMounted, ref } from 'vue'
import { useCategoriesStore } from '../../stores/categories'
import { ApiError, type FieldErrors } from '../../services/http'
import type { Category } from '../../services/categoriesApi'
import { CATEGORY_SWATCHES, categorySwatchHex } from './categorySwatches'
import BaseButton from '../../ui/BaseButton.vue'
import Card from '../../ui/Card.vue'
import EmptyState from '../../ui/EmptyState.vue'

const store = useCategoriesStore()

/** The resolved hex of every suggested swatch (the palette itself lives in tokens.css). */
const swatchHexes = ref<string[]>([])

function resolveSwatches(): void {
  swatchHexes.value = CATEGORY_SWATCHES.map((_, index) =>
    categorySwatchHex(index, document.documentElement),
  )
}

const name = ref('')
/** The color input always holds a value (a color input cannot be empty); '' means no color. */
const colorInput = ref('')
const saving = ref(false)
const fieldErrors = ref<FieldErrors>({})
const formError = ref<string | null>(null)
const nameInput = ref<HTMLInputElement | null>(null)

const editingId = ref<string | null>(null)
const editName = ref('')
/** Like the create form: the color input cannot be empty, so '' means no color. */
const editColorInput = ref('')
const editSaving = ref(false)
const editFieldErrors = ref<FieldErrors>({})
const editFormError = ref<string | null>(null)

const confirmingDeleteId = ref<string | null>(null)
const deleting = ref(false)
const deleteError = ref<string | null>(null)

const heading = computed(() => (editingId.value ? 'Edit category' : 'New category'))

function applyErrors(
  caught: unknown,
  target: { fields: FieldErrors; message: string | null },
): void {
  if (caught instanceof ApiError && caught.isValidation) {
    target.fields = caught.errors
    target.message = caught.errors.body?.[0] ?? null
  } else {
    target.fields = {}
    target.message = caught instanceof ApiError ? caught.message : 'The category could not be saved.'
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
    await store.create({ name: name.value.trim(), color: colorInput.value || null })
    name.value = ''
    colorInput.value = ''
  } catch (caught) {
    const target = { fields: {}, message: null } as { fields: FieldErrors; message: string | null }
    applyErrors(caught, target)
    fieldErrors.value = target.fields
    formError.value = target.message
    nameInput.value?.focus()
  } finally {
    saving.value = false
  }
}

function startEdit(category: Category): void {
  editingId.value = category.id
  editName.value = category.name
  editColorInput.value = category.color ?? ''
  editFieldErrors.value = {}
  editFormError.value = null
  confirmingDeleteId.value = null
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
      name: editName.value.trim(),
      color: editColorInput.value || null,
    })
    editingId.value = null
  } catch (caught) {
    const target = { fields: {}, message: null } as { fields: FieldErrors; message: string | null }
    applyErrors(caught, target)
    editFieldErrors.value = target.fields
    editFormError.value = target.message
  } finally {
    editSaving.value = false
  }
}

function askDelete(id: string): void {
  confirmingDeleteId.value = id
  deleteError.value = null
}

async function onDelete(id: string): Promise<void> {
  if (deleting.value) {
    return
  }
  deleting.value = true
  deleteError.value = null
  try {
    await store.remove(id)
    confirmingDeleteId.value = null
  } catch (caught) {
    deleteError.value =
      caught instanceof ApiError ? caught.message : 'The category could not be deleted.'
  } finally {
    deleting.value = false
  }
}

onMounted(() => {
  resolveSwatches()
  void store.load()
})
</script>

<template>
  <section
    aria-labelledby="categories-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="categories-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="categories-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Categories
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted">
          Groups for tasks. Deleting a category leaves its tasks uncategorized.
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/tasks" data-testid="back-to-tasks">
          Back to tasks
        </BaseButton>
      </div>
    </header>

    <ul
      v-if="store.loading && !store.loaded"
      class="mt-5 space-y-2"
      aria-hidden="true"
      data-testid="categories-loading"
    >
      <li
        v-for="index in 3"
        :key="index"
        class="animate-pulse rounded-xl border border-line bg-surface p-4 shadow-card"
        data-testid="category-skeleton-row"
      >
        <div class="flex items-center gap-3">
          <span class="h-3 w-3 shrink-0 rounded-pill bg-surface-2" />
          <span class="h-3.5 w-1/3 rounded-pill bg-surface-2" />
          <span class="ml-auto h-8 w-24 rounded-pill bg-surface-2" />
        </div>
      </li>
    </ul>

    <div
      v-else-if="store.error"
      class="mt-5 rounded-xl border border-danger bg-danger-soft p-4"
      role="alert"
      data-testid="categories-error"
    >
      <p class="text-sm font-medium text-danger">{{ store.error.message }}</p>
      <BaseButton variant="secondary" size="sm" class="mt-2" @click="store.load()">
        Retry
      </BaseButton>
    </div>

    <template v-else>
      <EmptyState
        v-if="store.items.length === 0"
        class="mt-5"
        title="No categories yet."
        description="Add one below to group your tasks."
        data-testid="categories-empty"
      />

      <ul v-else class="mt-5 space-y-2" data-testid="category-list">
        <Card
          v-for="category in store.items"
          :key="category.id"
          as="li"
          padding="sm"
          :data-testid="`category-${category.id}`"
        >
          <div v-if="editingId !== category.id" class="flex flex-wrap items-center gap-2">
            <span
              v-if="category.color"
              class="inline-block h-3 w-3 shrink-0 rounded-pill border border-line"
              :style="{ backgroundColor: category.color }"
              aria-hidden="true"
            />
            <span class="min-w-0 break-words text-[15px] font-semibold text-ink">
              {{ category.name }}
            </span>
            <span v-if="category.color" class="font-mono text-xs font-medium text-muted">
              {{ category.color }}
            </span>
            <div class="ml-auto flex gap-2">
              <BaseButton
                variant="secondary"
                size="sm"
                :aria-label="`Edit ${category.name}`"
                @click="startEdit(category)"
              >
                Edit
              </BaseButton>
              <BaseButton
                variant="danger"
                size="sm"
                :aria-label="`Delete ${category.name}`"
                @click="askDelete(category.id)"
              >
                Delete
              </BaseButton>
            </div>
          </div>

          <form v-else class="flex flex-wrap items-end gap-3" @submit.prevent="onSaveEdit">
            <div class="min-w-0 flex-1 basis-64">
              <label
                :for="`edit-name-${category.id}`"
                class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
              >
                Name
              </label>
              <input
                :id="`edit-name-${category.id}`"
                v-model="editName"
                type="text"
                maxlength="50"
                class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink"
                :class="editFieldErrors.name ? 'border-danger' : 'border-line'"
                :aria-invalid="editFieldErrors.name ? 'true' : undefined"
                :aria-describedby="
                  editFieldErrors.name ? `edit-name-error-${category.id}` : undefined
                "
              />
            </div>
            <div>
              <label
                :for="`edit-color-${category.id}`"
                class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
              >
                Color
              </label>
              <input
                :id="`edit-color-${category.id}`"
                v-model="editColorInput"
                type="color"
                class="mt-1.5 block h-9 w-12 rounded-md border border-line"
              />
            </div>
            <BaseButton type="submit" size="sm" :disabled="editSaving">
              {{ editSaving ? 'Saving…' : 'Save' }}
            </BaseButton>
            <BaseButton variant="secondary" size="sm" @click="cancelEdit">Cancel</BaseButton>
          </form>

          <p
            v-if="editingId === category.id && editFieldErrors.name"
            :id="`edit-name-error-${category.id}`"
            class="mt-2 text-sm text-danger"
            data-testid="category-edit-error"
          >
            {{ editFieldErrors.name[0] }}
          </p>
          <p
            v-if="editingId === category.id && editFormError"
            class="mt-2 text-sm text-danger"
            role="alert"
          >
            {{ editFormError }}
          </p>

          <div
            v-if="confirmingDeleteId === category.id"
            class="mt-3 rounded-lg border border-danger bg-danger-soft p-3"
            data-testid="category-delete-confirmation"
          >
            <p class="text-sm font-medium text-danger">
              Delete “{{ category.name }}”? Its tasks become uncategorized; the tasks themselves
              are not deleted.
            </p>
            <div class="mt-2 flex flex-wrap gap-2">
              <BaseButton
                variant="danger"
                size="sm"
                :disabled="deleting"
                data-testid="category-delete-confirm"
                @click="onDelete(category.id)"
              >
                Yes, delete
              </BaseButton>
              <BaseButton
                variant="secondary"
                size="sm"
                @click="confirmingDeleteId = null"
              >
                Cancel
              </BaseButton>
            </div>
            <p v-if="deleteError" class="mt-2 text-sm text-danger" role="alert">{{ deleteError }}</p>
          </div>
        </Card>
      </ul>

      <Card as="form" class="mt-6" aria-labelledby="category-form-heading" @submit.prevent="onCreate">
        <h2 id="category-form-heading" class="text-lg font-bold tracking-[-0.01em] text-ink">
          {{ heading }}
        </h2>

        <div class="mt-3 flex flex-wrap items-end gap-3">
          <div class="min-w-0 flex-1 basis-64">
            <label
              for="category-name"
              class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
            >
              Name
            </label>
            <input
              id="category-name"
              ref="nameInput"
              v-model="name"
              type="text"
              maxlength="50"
              required
              class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink placeholder:text-muted"
              :class="fieldErrors.name ? 'border-danger' : 'border-line'"
              :aria-invalid="fieldErrors.name ? 'true' : undefined"
              :aria-describedby="fieldErrors.name ? 'category-name-error' : undefined"
              data-testid="category-name-input"
            />
          </div>
          <div>
            <span class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">Color</span>
            <div class="mt-1.5 flex items-center gap-2">
              <input
                id="category-color"
                v-model="colorInput"
                type="color"
                aria-label="Color"
                class="block h-9 w-12 rounded-md border border-line"
              />
              <button
                v-if="colorInput"
                type="button"
                class="text-xs font-medium text-muted underline hover:text-ink"
                aria-label="Remove the color"
                @click="colorInput = ''"
              >
                No color
              </button>
              <div class="flex flex-wrap gap-1" role="group" aria-label="Suggested colors">
                <button
                  v-for="(suggestion, index) in CATEGORY_SWATCHES"
                  :key="suggestion"
                  type="button"
                  class="h-5 w-5 rounded-pill border border-line"
                  :style="{ backgroundColor: suggestion }"
                  :aria-label="`Use color ${index + 1}`"
                  :aria-pressed="colorInput === swatchHexes[index]"
                  @click="colorInput = swatchHexes[index] ?? ''"
                />
              </div>
            </div>
          </div>
          <BaseButton type="submit" :disabled="saving" data-testid="category-submit">
            {{ saving ? 'Saving…' : 'Add category' }}
          </BaseButton>
        </div>

        <p
          v-if="fieldErrors.name"
          id="category-name-error"
          class="mt-2 text-sm text-danger"
          data-testid="category-name-error"
        >
          {{ fieldErrors.name[0] }}
        </p>
        <p
          v-if="fieldErrors.color"
          class="mt-2 text-sm text-danger"
          data-testid="category-color-error"
        >
          {{ fieldErrors.color[0] }}
        </p>
        <p
          v-if="formError"
          class="mt-2 text-sm text-danger"
          role="alert"
          data-testid="category-form-error"
        >
          {{ formError }}
        </p>
      </Card>
    </template>
  </section>
</template>
