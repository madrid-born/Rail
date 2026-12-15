<script setup lang="ts">
import type { PageName } from '../navigation';

type IconName = PageName | 'heart' | 'share' | 'flag';
defineProps<{ name: IconName }>();

const paths: Record<IconName, string[]> = {
  flag: ['M5 21V4m0 1c5-5 9 4 15 0v11c-6 4-10-5-15 0'],
  heart: ['M20.8 4.7a5.5 5.5 0 0 0-7.8 0L12 5.8l-1.1-1.1a5.5 5.5 0 0 0-7.8 7.8L12 21l8.8-8.5a5.5 5.5 0 0 0 0-7.8Z'],
  share: ['M15 5a3 3 0 1 0 6 0 3 3 0 1 0-6 0M3 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0m3-1.5 7-4m-7 7 7 4M15 19a3 3 0 1 0 6 0 3 3 0 1 0-6 0'],
  map: ['m3 5 6-2 6 2 6-2v16l-6 2-6-2-6 2Z', 'M9 3v16M15 5v16'],
  stations: ['M9 3h6a4 4 0 0 1 4 4v7a4 4 0 0 1-4 4H9a4 4 0 0 1-4-4V7a4 4 0 0 1 4-4Z', 'M5 10h14M12 3v7M8 18l-2 3m10-3 2 3', 'M8 14h1m6 0h1'],
  saved: ['M6 21V5a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v16l-6-4Z'],
  settings: ['m9 3-.6 2.1-1.9 1.1-2.1-.5-2 3.5L4 10.8v2.4l-1.6 1.6 2 3.5 2.1-.5 1.9 1.1L9 21h4l.6-2.1 1.9-1.1 2.1.5 2-3.5-1.6-1.6v-2.4l1.6-1.6-2-3.5-2.1.5-1.9-1.1L13 3Z'],
};
</script>

<template>
  <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false">
    <path v-for="path in paths[name]" :key="path" :d="path" />
    <circle v-if="name === 'settings'" cx="11" cy="12" r="3" />
  </svg>
</template>
