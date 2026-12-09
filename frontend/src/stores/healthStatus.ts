import { ref } from 'vue'
import { defineStore } from 'pinia'
import { checkHealth, type HealthResult } from '../services/healthService'

/**
 * Small store for the system status page: holds the last health result and the
 * loading flag. `checkHealth` never throws, so `load` only manages the flags.
 */
export const useHealthStatusStore = defineStore('healthStatus', () => {
  const result = ref<HealthResult | null>(null)
  const loading = ref(false)

  async function load(): Promise<void> {
    loading.value = true
    try {
      result.value = await checkHealth()
    } finally {
      loading.value = false
    }
  }

  return { result, loading, load }
})
