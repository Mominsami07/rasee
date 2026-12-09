<script setup lang="ts">
/**
 * The bottom of the sidebar (design-tracking.md 2, 4.5):
 *
 * - the live health dot: "All systems calm" when /health/ready is healthy, "API unreachable"
 *   (danger) when it is unreachable or unhealthy;
 * - the model name of the assistant status;
 * - the ThemeSwitch (System / Periwinkle / Warm / Dark);
 * - "Your name", which opens a small modal to set or clear the profile name.
 */
import { computed, onMounted, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { UserRound } from 'lucide-vue-next'
import Modal from '../../ui/Modal.vue'
import BaseButton from '../../ui/BaseButton.vue'
import ThemeSwitch from './ThemeSwitch.vue'
import { useHealthStatusStore } from '../../stores/healthStatus'
import { useProfileStore, USER_NAME_MAX_LENGTH } from '../../stores/profile'
import { getAssistantStatus } from '../../services/assistantApi'

const props = defineProps<{ rail: boolean }>()

const health = useHealthStatusStore()
const { result } = storeToRefs(health)

const profile = useProfileStore()
const { userName } = storeToRefs(profile)

const model = ref<string | null>(null)
const nameOpen = ref(false)
const nameInput = ref(userName.value)
const nameError = ref<string | null>(null)

const healthState = computed<'ready' | 'down' | 'unknown'>(() => {
  const current = result.value
  if (!current) return 'unknown'
  return current.state === 'healthy' ? 'ready' : 'down'
})

const healthText = computed(() => {
  if (healthState.value === 'ready') return 'All systems calm'
  if (healthState.value === 'down') return 'API unreachable'
  return 'Checking the API…'
})

function openName(): void {
  nameInput.value = userName.value
  nameError.value = null
  nameOpen.value = true
}

function saveName(): void {
  const trimmed = nameInput.value.trim()
  if (Array.from(trimmed).length > USER_NAME_MAX_LENGTH) {
    nameError.value = `A name has at most ${USER_NAME_MAX_LENGTH} characters.`
    return
  }
  profile.setUserName(nameInput.value)
  nameOpen.value = false
}

function clearName(): void {
  profile.clearUserName()
  nameInput.value = ''
  nameOpen.value = false
}

onMounted(async () => {
  void health.load()
  try {
    const status = await getAssistantStatus()
    model.value = status.model
  } catch {
    model.value = null
  }
})
</script>

<template>
  <div class="flex flex-col gap-3 border-t border-line px-3 py-4" :class="props.rail ? 'items-center' : 'max-[1279px]:items-center'">
    <p
      class="flex items-center gap-2 text-xs font-medium"
      :class="[
        healthState === 'down' ? 'text-danger' : 'text-muted',
        props.rail ? '' : 'max-[1279px]:sr-only',
      ]"
      data-testid="health-line"
    >
      <span
        aria-hidden="true"
        class="inline-block h-2 w-2 shrink-0 rounded-pill"
        :class="healthState === 'down' ? 'bg-danger' : healthState === 'ready' ? 'bg-success' : 'bg-muted'"
      />
      <span>{{ healthText }}</span>
    </p>

    <p
      v-if="model"
      class="truncate text-[11px] font-medium text-muted"
      :class="props.rail ? 'sr-only' : 'max-[1279px]:sr-only'"
      data-testid="model-name"
    >
      Model <span class="font-mono">{{ model }}</span>
    </p>

    <ThemeSwitch
      class="flex-wrap"
      :class="props.rail ? 'sr-only' : 'max-[1279px]:sr-only'"
    />

    <button
      type="button"
      class="flex h-10 w-full items-center gap-2.5 rounded-md px-2.5 text-sm font-semibold text-muted transition-colors duration-150 ease-out hover:bg-surface-2 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
      :class="props.rail ? 'h-11 w-11 justify-center px-0' : 'max-[1279px]:h-11 max-[1279px]:w-11 max-[1279px]:justify-center max-[1279px]:px-0'"
      :aria-label="userName ? `Your name: ${userName}` : 'Your name'"
      :title="'Your name'"
      data-testid="profile-button"
      @click="openName"
    >
      <UserRound :size="18" aria-hidden="true" class="shrink-0" />
      <span class="min-w-0 truncate" :class="props.rail ? 'sr-only' : 'max-[1279px]:sr-only'">
        {{ userName || 'Your name' }}
      </span>
    </button>

    <Modal :open="nameOpen" title="Your name" @close="nameOpen = false">
      <form class="flex flex-col gap-3" @submit.prevent="saveName">
        <label class="flex flex-col gap-1 text-sm font-semibold text-ink" for="profile-name-input">
          What should Rasee call you?
          <input
            id="profile-name-input"
            v-model="nameInput"
            type="text"
            :maxlength="USER_NAME_MAX_LENGTH"
            autocomplete="given-name"
            class="h-10 rounded-md bg-surface-2 px-3 text-sm font-normal text-ink outline-none focus-visible:ring-2 focus-visible:ring-focus"
          />
        </label>
        <p class="text-xs text-muted">Up to {{ USER_NAME_MAX_LENGTH }} characters, stored in this browser only.</p>
        <p v-if="nameError" class="text-xs font-medium text-danger" role="alert">{{ nameError }}</p>
        <div class="flex justify-end gap-2">
          <BaseButton variant="ghost" @click="nameOpen = false">Cancel</BaseButton>
          <BaseButton v-if="userName" variant="secondary" data-testid="clear-name" @click="clearName">
            Clear
          </BaseButton>
          <BaseButton type="submit" data-testid="save-name">Save</BaseButton>
        </div>
      </form>
    </Modal>
  </div>
</template>
