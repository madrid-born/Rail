<script setup lang="ts">
import { inject, onBeforeUnmount, watch } from 'vue';
import { pageHeadingKey } from '../composables/pageHeading';

const props = defineProps<{ title: string; description?: string; color?: string }>();
const heading = inject(pageHeadingKey, undefined);
const owner = Symbol('heading-owner');
watch([() => props.title, () => props.color], ([title, color]) => {
  if (heading) heading.value = { owner, title, color };
}, { immediate: true });
onBeforeUnmount(() => {
  if (heading?.value?.owner === owner) heading.value = undefined;
});
</script>

<template>
  <div class="page-heading" :class="{ 'heading-with-actions': $slots.actions }">
    <div>
      <h1>{{ title }}</h1>
      <p v-if="description !== undefined || $slots.description"><slot name="description">{{ description }}</slot></p>
    </div>
    <slot name="actions" />
  </div>
</template>

<style scoped>
.heading-with-actions { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
.heading-with-actions > :first-child { min-width: 0; }
.heading-with-actions > :deep(.report-flag) { margin-block-start: 12px; }
</style>
