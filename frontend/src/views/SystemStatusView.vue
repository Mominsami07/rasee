<script setup lang="ts">
/**
 * System status at `/system-status` (design-tracking.md R-06): the readiness of the API and its
 * PostgreSQL connection, restyled with the UI kit.
 *
 * The state line and every check come from `/health/ready` as they are; nothing is invented.
 */
import { computed, onMounted } from 'vue'
import { storeToRefs } from 'pinia'
import { useHealthStatusStore } from '../stores/healthStatus'
import type { HealthCheckEntry } from '../services/healthService'
import BaseButton from '../ui/BaseButton.vue'
import Card from '../ui/Card.vue'
import EmptyState from '../ui/EmptyState.vue'
import Pill from '../ui/Pill.vue'
import Spinner from '../ui/Spinner.vue'

const store = useHealthStatusStore()
const { result, loading } = storeToRefs(store)

const checks = computed<HealthCheckEntry[]>(() => {
  const current = result.value
  if (current && current.state !== 'unreachable') {
    return current.report?.checks ?? []
  }
  return []
})

const headline = computed<string>(() => {
  if (loading.value) return 'Checking…'
  if (!result.value) return 'Not checked yet'
  switch (result.value.state) {
    case 'healthy':
      return 'Healthy: the API and database are responding.'
    case 'unhealthy':
      return 'Unhealthy: the API is up but a dependency is not ready.'
    case 'unreachable':
      return 'Cannot reach API.'
  }
})

const detail = computed<string | null>(() => {
  if (!result.value) return null
  if (result.value.state === 'unreachable') return result.value.message
  const timestamp = result.value.report?.timestampUtc
  return timestamp ? `Last report: ${timestamp}` : null
})

/** The tone of the overall state pill. */
const stateTone = computed<'success' | 'warning' | 'danger' | 'neutral'>(() => {
  if (loading.value || !result.value) return 'neutral'
  switch (result.value.state) {
    case 'healthy':
      return 'success'
    case 'unhealthy':
      return 'warning'
    case 'unreachable':
      return 'danger'
  }
})

/** The tone of one check's status word (the server's own status text). */
function checkTone(status: string): 'success' | 'warning' | 'danger' | 'neutral' {
  const word = status.toLowerCase()
  if (word === 'healthy' || word === 'up' || word === 'ok') return 'success'
  if (word === 'degraded' || word === 'warning') return 'warning'
  if (word === 'unhealthy' || word === 'down' || word === 'error') return 'danger'
  return 'neutral'
}

function retry(): void {
  void store.load()
}

onMounted(retry)
</script>

<template>
  <section
    aria-labelledby="system-status-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="system-status-view"
  >
    <header class="min-w-0">
      <h1
        id="system-status-heading"
        class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
      >
        System status
      </h1>
      <p class="mt-0.5 text-sm font-medium text-muted">
        Readiness of the API and its PostgreSQL connection.
      </p>
    </header>

    <Card class="mt-5">
      <div class="flex flex-wrap items-start justify-between gap-3">
        <div class="min-w-0">
          <p class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">Status</p>

          <div class="mt-2" aria-live="polite" data-testid="status-region">
            <p v-if="loading" data-testid="status-loading" class="mt-1">
              <Spinner label="Checking…" />
            </p>

            <template v-else-if="result">
              <p
                v-if="result.state === 'healthy'"
                data-testid="status-healthy"
                class="mt-1 text-lg font-semibold text-ink"
              >
                <span aria-hidden="true">✔</span> Healthy
              </p>
              <p
                v-else-if="result.state === 'unhealthy'"
                data-testid="status-unhealthy"
                class="mt-1 text-lg font-semibold text-ink"
              >
                <span aria-hidden="true">!</span> Unhealthy
              </p>
              <p v-else data-testid="status-unreachable" class="mt-1 text-lg font-semibold text-ink">
                <span aria-hidden="true">✖</span> Cannot reach API
              </p>

              <p class="mt-1 text-sm text-ink">{{ headline }}</p>
              <p v-if="detail" data-testid="status-detail" class="mt-1 text-sm text-muted">
                {{ detail }}
              </p>
            </template>

            <p v-else data-testid="status-idle" class="mt-1 font-medium text-ink">Not checked yet</p>
          </div>
        </div>

        <Pill :tone="stateTone" data-testid="status-pill">
          {{ loading ? 'Checking' : (result?.state ?? 'Not checked') }}
        </Pill>
      </div>

      <ul v-if="checks.length > 0" data-testid="check-list" class="mt-4 space-y-2">
        <Card
          v-for="check in checks"
          :key="check.name"
          as="li"
          variant="tinted"
          padding="sm"
          :data-testid="`check-${check.name}`"
        >
          <div class="flex flex-wrap items-center gap-2">
            <p class="text-[15px] font-semibold text-ink">
              {{ check.name }}: {{ check.status }}
            </p>
            <Pill :tone="checkTone(check.status)">{{ check.status }}</Pill>
          </div>
          <p v-if="check.description" class="mt-1 text-sm text-muted">{{ check.description }}</p>
          <p v-if="typeof check.durationMs === 'number'" class="mt-1 font-mono text-xs text-muted">
            {{ check.durationMs }} ms
          </p>
        </Card>
      </ul>

      <EmptyState
        v-else-if="!loading && result && result.state !== 'unreachable'"
        class="mt-4"
        title="No checks reported."
        description="The readiness endpoint answered without any check entries."
        data-testid="checks-empty"
      />

      <BaseButton
        variant="secondary"
        size="sm"
        class="mt-4"
        data-testid="retry-button"
        :disabled="loading"
        @click="retry"
      >
        Retry
      </BaseButton>
    </Card>
  </section>
</template>
