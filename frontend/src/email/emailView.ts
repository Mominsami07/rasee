/**
 * Small pure helpers of the email views (formatting only; no email text is ever interpreted).
 */

import type { EmailDraftStatus, GmailAddress, GmailImportance } from '../services/gmailApi'
import type { PillTone } from '../ui/Pill.vue'

/** The sender as shown in a list: the display name, else the address. */
export function senderText(from: GmailAddress): string {
  return from.name.trim() !== '' ? from.name : from.address
}

/** One address as shown in a detail header: "Name <address>" or just the address. */
export function addressText(address: GmailAddress): string {
  return address.name.trim() !== '' ? `${address.name} <${address.address}>` : address.address
}

/** A short local date and time; an unparsable value is shown as it came (never hidden). */
export function formatDate(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return iso
  }
  return date.toLocaleString(undefined, {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })
}

/** The badge text of an importance level. */
export function importanceLabel(importance: GmailImportance): string {
  if (importance.level === 'high') return 'Important'
  if (importance.level === 'low') return 'Low priority'
  return 'Normal'
}

/** The pill tone of an importance level (design-tracking.md 4.1 tokens, no raw colour). */
export function importanceTone(importance: GmailImportance): PillTone {
  if (importance.level === 'high') return 'warning'
  if (importance.level === 'low') return 'muted'
  return 'neutral'
}

/** The pill tone of one draft status (the server's status word, never invented). */
export function draftStatusTone(status: EmailDraftStatus): PillTone {
  switch (status) {
    case 'created':
      return 'success'
    case 'failed':
      return 'danger'
    case 'rejected':
      return 'muted'
    case 'approving':
      return 'warning'
    default:
      return 'info'
  }
}

/** True only for a URL that is safe to open as a Google consent page. */
export function isGoogleConsentUrl(url: string): boolean {
  return url.startsWith('https://accounts.google.com/')
}

/**
 * Opens the consent page. It is a named function so a test can check that the browser is sent
 * to the Google consent URL (and nowhere else) without navigating jsdom.
 */
export function navigateToConsent(url: string): void {
  window.location.assign(url)
}

/** The plain message of a `?result=` word of the Google callback redirect. */
export function googleResultMessage(word: string | null): { text: string; tone: 'ok' | 'error' | 'info' } | null {
  switch (word) {
    case 'connected':
      return { text: 'Google is connected.', tone: 'ok' }
    case 'denied':
      return { text: 'You refused access on the Google consent screen. Nothing was connected.', tone: 'info' }
    case 'invalid_state':
      return {
        text: 'This consent link is no longer valid (it expired or was already used). Start the connection again.',
        tone: 'error',
      }
    case 'error':
      return {
        text: 'Google could not be connected. Nothing was stored; try again or check the server log.',
        tone: 'error',
      }
    default:
      return null
  }
}
