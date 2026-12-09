import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { readStoredString, writeStoredString } from './storage'

export const USER_NAME_STORAGE_KEY = 'pe.userName'

/** The longest name kept (design-tracking.md section 9: up to 40 characters). */
export const USER_NAME_MAX_LENGTH = 40

/**
 * Trims the name, cuts it to 40 characters and keeps it plain text.
 * Returns '' for "no name".
 */
export function normalizeUserName(raw: string | null | undefined): string {
  const trimmed = (raw ?? '').trim()
  return Array.from(trimmed).slice(0, USER_NAME_MAX_LENGTH).join('')
}

/**
 * The profile store: the user's name, shown in the Dashboard greeting.
 * It lives in the browser only (localStorage `pe.userName`); no backend change.
 */
export const useProfileStore = defineStore('profile', () => {
  const userName = ref<string>(normalizeUserName(readStoredString(USER_NAME_STORAGE_KEY)))

  const hasName = computed(() => userName.value !== '')

  function setUserName(raw: string): void {
    const next = normalizeUserName(raw)
    userName.value = next
    writeStoredString(USER_NAME_STORAGE_KEY, next === '' ? null : next)
  }

  function clearUserName(): void {
    userName.value = ''
    writeStoredString(USER_NAME_STORAGE_KEY, null)
  }

  return { userName, hasName, setUserName, clearUserName }
})
