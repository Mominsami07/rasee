<script setup lang="ts">
/**
 * One chat bubble (design-tracking.md 3 R-05, image 6).
 *
 * - UserBubble: the inverse (deep ink) bubble on the right, max 70% wide, exactly as typed
 *   (plain interpolation, never markup).
 * - AssistantBubble: the tinted bubble on the left with an avatar dot; the answer goes through
 *   the small safe formatter of `formatChat.ts`, which gives plain data nodes (paragraphs,
 *   lists, bold, italic, code) rendered by this template with interpolation only. HTML in a
 *   model answer is shown literally.
 */
import { computed } from 'vue'
import type { MessageResponse } from '../../services/assistantApi'
import { formatChat } from '../../assistant/formatChat'

const props = defineProps<{ message: MessageResponse }>()

const isAssistant = computed(() => props.message.role === 'assistant')
const blocks = computed(() => (isAssistant.value ? formatChat(props.message.content ?? '') : []))
</script>

<template>
  <li
    class="flex min-w-0 gap-2"
    :class="message.role === 'user' ? 'justify-end' : 'justify-start'"
    :data-testid="`chat-message-${message.role}`"
  >
    <span
      v-if="isAssistant"
      class="mt-1 inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-pill bg-ai-soft text-[11px] font-bold text-ai"
      aria-hidden="true"
      data-testid="assistant-avatar"
    >
      ✦
    </span>

    <div
      class="min-w-0 rounded-xl px-3.5 py-2.5 text-sm break-words"
      :class="
        message.role === 'user'
          ? 'max-w-[70%] bg-inverse whitespace-pre-wrap text-on-inverse'
          : 'max-w-[85%] bg-surface-2 text-ink'
      "
    >
      <p class="sr-only">{{ message.role === 'user' ? 'You said:' : 'Assistant said:' }}</p>

      <span v-if="!isAssistant" data-testid="chat-message-text">{{ message.content }}</span>

      <div v-else class="space-y-2" data-testid="chat-message-text">
        <template v-for="(block, blockIndex) in blocks" :key="blockIndex">
          <p v-if="block.type === 'paragraph'" class="whitespace-pre-line">
            <template v-for="(node, nodeIndex) in block.content" :key="nodeIndex">
              <template v-if="node.type === 'text'">{{ node.text }}</template>
              <br v-else-if="node.type === 'break'" />
              <code
                v-else-if="node.type === 'code'"
                class="rounded-sm bg-surface px-1 py-0.5 font-mono text-[0.9em]"
                >{{ node.text }}</code
              >
              <strong v-else-if="node.type === 'bold'"
                ><template v-for="(child, childIndex) in node.children" :key="childIndex">
                  <template v-if="child.type === 'text'">{{ child.text }}</template>
                  <code
                    v-else-if="child.type === 'code'"
                    class="rounded-sm bg-surface px-1 py-0.5 font-mono text-[0.9em]"
                    >{{ child.text }}</code
                  >
                  <em v-else-if="child.type === 'italic'">{{
                    child.children.map((entry) => ('text' in entry ? entry.text : '')).join('')
                  }}</em>
                  <br v-else-if="child.type === 'break'" />
                </template></strong
              >
              <em v-else-if="node.type === 'italic'"
                ><template v-for="(child, childIndex) in node.children" :key="childIndex">
                  <template v-if="child.type === 'text'">{{ child.text }}</template>
                  <code
                    v-else-if="child.type === 'code'"
                    class="rounded-sm bg-surface px-1 py-0.5 font-mono text-[0.9em]"
                    >{{ child.text }}</code
                  >
                </template></em
              >
            </template>
          </p>

          <ol v-else-if="block.ordered" class="list-outside list-decimal pl-5" :start="block.start">
            <li v-for="(item, itemIndex) in block.items" :key="itemIndex">
              <template v-for="(node, nodeIndex) in item" :key="nodeIndex">
                <template v-if="node.type === 'text'">{{ node.text }}</template>
                <code
                  v-else-if="node.type === 'code'"
                  class="rounded-sm bg-surface px-1 py-0.5 font-mono text-[0.9em]"
                  >{{ node.text }}</code
                >
                <strong v-else-if="node.type === 'bold'">{{
                  node.children.map((entry) => ('text' in entry ? entry.text : '')).join('')
                }}</strong>
                <em v-else-if="node.type === 'italic'">{{
                  node.children.map((entry) => ('text' in entry ? entry.text : '')).join('')
                }}</em>
              </template>
            </li>
          </ol>

          <ul v-else class="list-outside list-disc pl-5">
            <li v-for="(item, itemIndex) in block.items" :key="itemIndex">
              <template v-for="(node, nodeIndex) in item" :key="nodeIndex">
                <template v-if="node.type === 'text'">{{ node.text }}</template>
                <code
                  v-else-if="node.type === 'code'"
                  class="rounded-sm bg-surface px-1 py-0.5 font-mono text-[0.9em]"
                  >{{ node.text }}</code
                >
                <strong v-else-if="node.type === 'bold'">{{
                  node.children.map((entry) => ('text' in entry ? entry.text : '')).join('')
                }}</strong>
                <em v-else-if="node.type === 'italic'">{{
                  node.children.map((entry) => ('text' in entry ? entry.text : '')).join('')
                }}</em>
              </template>
            </li>
          </ul>
        </template>
      </div>
    </div>
  </li>
</template>
