<script setup lang="ts">
/**
 * The Google connection page at `/settings/google` (shared by Gmail and Calendar).
 *
 * The backend redirects here after consent with `?result=connected|denied|invalid_state|error`
 * (`BuildFrontendRedirect`): the plain message is shown once and the query is removed from the
 * URL, so a reload does not repeat it. The status panel always comes from `/api/google/status`.
 */
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useEmailStore } from '../../stores/email'
import { googleResultMessage, isGoogleConsentUrl, navigateToConsent } from '../../email/emailView'
import BaseButton from '../../ui/BaseButton.vue'
import Card from '../../ui/Card.vue'
import EmptyState from '../../ui/EmptyState.vue'
import Pill from '../../ui/Pill.vue'
import Spinner from '../../ui/Spinner.vue'

const route = useRoute()
const router = useRouter()
const store = useEmailStore()
const { googleStatus, googleLoading, googleError, googleStarting, googleDisconnecting } =
  storeToRefs(store)

const resultWord = ref<string | null>(null)
const confirmingDisconnect = ref(false)
const connectError = ref<string | null>(null)

const resultMessage = computed(() => googleResultMessage(resultWord.value))

const statusText = computed(() => {
  if (!googleStatus.value) return 'Unknown'
  if (googleStatus.value.connected) return 'Connected'
  if (googleStatus.value.status === 'reconnectNeeded') return 'Reconnect needed'
  return 'Not connected'
})

/** The tone of the connection pill (connected, reconnect, not connected). */
const connectionTone = computed<'success' | 'warning' | 'muted'>(() => {
  if (!googleStatus.value) return 'muted'
  if (googleStatus.value.connected) return 'success'
  if (googleStatus.value.status === 'reconnectNeeded') return 'warning'
  return 'muted'
})

/** The alert style of the one-time consent result (ok, info, error). */
const resultClass = computed(() => {
  switch (resultMessage.value?.tone) {
    case 'ok':
      return 'border-success bg-success-soft text-success'
    case 'info':
      return 'border-warning bg-warning-soft text-warning'
    default:
      return 'border-danger bg-danger-soft text-danger'
  }
})

/** True when Calendar cannot be used with the stored grant: reconnect to allow it (D-012). */
const calendarNeedsReconnect = computed(
  () =>
    googleStatus.value !== null &&
    googleStatus.value.connected &&
    googleStatus.value.features.calendar === false,
)

function allowedText(allowed: boolean): string {
  return allowed ? 'allowed' : 'not allowed'
}

function readResult(): void {
  const raw = route.query.result
  const word = Array.isArray(raw) ? raw[0] : raw
  resultWord.value = typeof word === 'string' ? word : null

  if (resultWord.value !== null) {
    // Remove the query from the URL: the message is a one-time outcome, not a state.
    const { result: _result, ...rest } = route.query
    void router.replace({ query: rest })
  }
}

async function onConnect(): Promise<void> {
  connectError.value = null
  const url = await store.startGoogleConnect()
  if (url === null) {
    return
  }
  if (!isGoogleConsentUrl(url)) {
    // Never navigate anywhere but the Google consent page.
    connectError.value =
      'The server returned an unexpected authorization address. Nothing was opened; check the Google options.'
    return
  }
  navigateToConsent(url)
}

async function onDisconnect(): Promise<void> {
  confirmingDisconnect.value = false
  await store.disconnectGoogleAccount()
}

readResult()

onMounted(() => {
  void store.loadGoogleStatus()
})
</script>

<template>
  <section
    aria-labelledby="google-settings-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="google-settings-view"
  >
    <header class="min-w-0">
      <h1
        id="google-settings-heading"
        class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
      >
        Google connection
      </h1>
      <p class="mt-0.5 text-sm font-medium text-muted">
        Gmail and Calendar use one Google authorization. Nothing is read before you ask for it, and
        nothing is ever sent from this app.
      </p>
    </header>

    <p
      v-if="resultMessage"
      class="mt-4 rounded-xl border p-4 text-sm font-medium"
      :class="resultClass"
      role="status"
      data-testid="google-result"
    >
      {{ resultMessage.text }}
    </p>

    <div
      v-if="googleError"
      class="mt-4 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="google-error"
    >
      <p class="font-medium">{{ googleError.message }}</p>
      <ul v-if="Object.keys(googleError.errors).length > 0" class="mt-1 list-inside list-disc">
        <li v-for="(messages, field) in googleError.errors" :key="field">
          <template v-for="message in messages" :key="message">{{ field }}: {{ message }}</template>
        </li>
      </ul>
    </div>

    <p
      v-if="connectError"
      class="mt-4 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="connect-error"
    >
      {{ connectError }}
    </p>

    <Card class="mt-5" data-testid="google-status">
      <div class="flex flex-wrap items-start justify-between gap-2">
        <h2 class="text-lg font-bold tracking-[-0.01em] text-ink">Status</h2>
        <Pill v-if="googleStatus && !googleLoading" :tone="connectionTone" data-testid="google-connection-pill">
          {{ statusText }}
        </Pill>
      </div>

      <p v-if="googleLoading" class="mt-3" role="status">
        <Spinner label="Loading the status…" />
      </p>

      <dl
        v-else-if="googleStatus"
        class="mt-3 grid grid-cols-1 gap-x-6 gap-y-3 text-sm lg:grid-cols-[auto_1fr]"
      >
        <dt class="font-medium text-muted">Mode</dt>
        <dd class="text-ink" data-testid="google-mode">
          {{ googleStatus.mode === 'fake' ? 'Demo (fake mail, no Google account)' : 'Live (Google)' }}
        </dd>

        <dt class="font-medium text-muted">Connection</dt>
        <dd class="text-ink" data-testid="google-connection">{{ statusText }}</dd>

        <dt class="font-medium text-muted">Account</dt>
        <dd class="break-words text-ink" data-testid="google-account">
          {{ googleStatus.accountEmail ?? 'Unknown' }}
        </dd>

        <dt class="font-medium text-muted">Granted scopes</dt>
        <dd class="min-w-0 text-ink" data-testid="google-scopes">
          <ul v-if="googleStatus.scopes.length > 0" class="list-inside list-disc break-all">
            <li v-for="scope in googleStatus.scopes" :key="scope" class="font-mono text-xs">
              {{ scope }}
            </li>
          </ul>
          <span v-else>None</span>
        </dd>

        <dt class="font-medium text-muted">Reconnect</dt>
        <dd class="text-ink" data-testid="google-reconnect">
          {{ googleStatus.reconnectReason ?? (googleStatus.status === 'reconnectNeeded' ? 'A new connection is required.' : 'Not needed') }}
        </dd>

        <dt class="font-medium text-muted">Features</dt>
        <dd class="text-ink" data-testid="google-features">
          <ul class="list-inside list-disc">
            <li data-testid="google-feature-gmail">Gmail: {{ allowedText(googleStatus.features.gmail) }}</li>
            <li data-testid="google-feature-calendar">Calendar: {{ allowedText(googleStatus.features.calendar) }}</li>
          </ul>
        </dd>
      </dl>

      <EmptyState
        v-else
        class="mt-3"
        title="No status was loaded."
        description="Connect Google below, or check that the API is running."
      />

      <div class="mt-5 flex flex-wrap items-center gap-2">
        <BaseButton
          :disabled="googleStarting || googleStatus?.mode === 'fake'"
          data-testid="google-connect"
          @click="onConnect"
        >
          {{ googleStarting ? 'Starting…' : 'Connect Google' }}
        </BaseButton>

        <BaseButton
          v-if="calendarNeedsReconnect"
          variant="secondary"
          :disabled="googleStarting"
          data-testid="google-reconnect-calendar"
          @click="onConnect"
        >
          {{ googleStarting ? 'Starting…' : 'Reconnect to allow Calendar' }}
        </BaseButton>

        <template v-if="!confirmingDisconnect">
          <BaseButton
            variant="secondary"
            :disabled="googleDisconnecting || googleStatus?.mode === 'fake' || !googleStatus?.accountEmail && !googleStatus?.connected"
            data-testid="google-disconnect"
            @click="confirmingDisconnect = true"
          >
            Disconnect
          </BaseButton>
        </template>
        <div
          v-else
          class="flex w-full flex-wrap items-center gap-2 rounded-lg border border-warning bg-warning-soft p-3"
          data-testid="disconnect-confirmation"
        >
          <p class="min-w-0 flex-1 text-sm font-medium text-warning">
            Disconnect Google? The stored authorization is revoked and deleted. You can connect
            again afterwards.
          </p>
          <BaseButton
            variant="danger"
            size="sm"
            :disabled="googleDisconnecting"
            data-testid="disconnect-confirm"
            @click="onDisconnect"
          >
            {{ googleDisconnecting ? 'Disconnecting…' : 'Yes, disconnect' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            size="sm"
            data-testid="disconnect-cancel"
            @click="confirmingDisconnect = false"
          >
            Cancel
          </BaseButton>
        </div>
      </div>

      <p v-if="googleStatus?.mode === 'fake'" class="mt-3 text-xs font-medium text-muted">
        Without a Google client the app uses demo data; connecting is not possible.
      </p>
    </Card>
  </section>
</template>
