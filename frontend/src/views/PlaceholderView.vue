<script setup lang="ts">
defineProps<{ title: string }>()
</script>

<template>
  <section class="min-w-0">
    <h1 class="text-2xl font-semibold">{{ title }}</h1>
    <p class="mt-2 text-muted">
      The {{ title }} module comes in a later sprint. Nothing is available here yet.
    </p>
  </section>
</template>
