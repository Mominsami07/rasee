<script setup lang="ts">
/**
 * The first-visit name card (design-tracking.md section 9, Q2): "What should Rasee call you?"
 * with a text field, Save and "Not now".
 *
 * - Save trims the name (the profile store also cuts it to 40 characters and stores it in
 *   `localStorage pe.userName`).
 * - "Not now" hides the card for good: the dismissal is remembered in
 *   `localStorage pe.namePromptDismissed`.
 * - The view only renders it when no name is set, so a saved name hides it too.
 *
 * The name is plain text: it is interpolated, never rendered as markup.
 */
import { ref } from 'vue'
import { useProfileStore, USER_NAME_MAX_LENGTH } from '../../stores/profile'
import { readStoredString, writeStoredString } from '../../stores/storage'
import BaseButton from '../../ui/BaseButton.vue'

/** The dismissal is remembered here (design-tracking.md section 9: skippable). */
const NAME_PROMPT_DISMISSED_KEY = 'pe.namePromptDismissed'

const profile = useProfileStore()

const dismissed = ref(readStoredString(NAME_PROMPT_DISMISSED_KEY) === 'true')
const draft = ref('')

function save(): void {
  profile.setUserName(draft.value)
  draft.value = ''
}

function dismiss(): void {
  writeStoredString(NAME_PROMPT_DISMISSED_KEY, 'true')
  dismissed.value = true
}
</script>

<template>
  <section
    v-if="!profile.hasName && !dismissed"
    class="rounded-xl border border-line bg-surface-2 p-4"
    aria-labelledby="name-prompt-title"
    data-testid="name-prompt"
  >
    <form class="flex flex-col gap-2 sm:flex-row sm:items-end" @submit.prevent="save">
      <div class="min-w-0 flex-1">
        <label
          id="name-prompt-title"
          for="name-prompt-input"
          class="text-sm font-semibold text-ink"
        >
          What should Rasee call you?
        </label>
        <input
          id="name-prompt-input"
          v-model="draft"
          type="text"
          :maxlength="USER_NAME_MAX_LENGTH"
          autocomplete="given-name"
          class="mt-1 h-9 w-full rounded-md bg-surface px-3 text-sm text-ink outline-none focus-visible:ring-2 focus-visible:ring-focus"
          data-testid="name-prompt-input"
        />
      </div>
      <div class="flex shrink-0 gap-2">
        <BaseButton type="submit" size="sm" data-testid="name-prompt-save">Save</BaseButton>
        <BaseButton variant="ghost" size="sm" data-testid="name-prompt-dismiss" @click="dismiss">
          Not now
        </BaseButton>
      </div>
    </form>
  </section>
</template>
