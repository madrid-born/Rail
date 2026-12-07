<script setup lang="ts">
import { computed, shallowRef, watch } from 'vue';
import { stationBorderStyle } from '../services/itineraryStyle';
import { metroLineColors, stationLabelLineIds } from '../services/metroGraph';
import { loadMetroLineColors, useNetworkCache } from '../services/network';
import type { MetroLine, Station } from '../services/network';

const props = defineProps<{ name: string; station?: Station; lineId?: number; lineIds?: number[];
  lines?: MetroLine[]; lineColors?: Record<string, string> }>();
const { snapshot } = useNetworkCache();
const fallbackLines = shallowRef<Pick<MetroLine, 'id' | 'color'>[]>([]);
const colors = computed(() => metroLineColors([
  ...fallbackLines.value, ...(snapshot.value?.data.lines ?? []), ...(props.lines ?? []),
  ...Object.entries(props.lineColors ?? {}).map(([id, color]) => ({ id: Number(id), color })),
]));
const lineIds = computed(() => props.lineIds ?? (props.station?.lines.length
  ? stationLabelLineIds(props.station) : props.lineId === undefined ? [] : [props.lineId]));
const missingColors = computed(() => lineIds.value.some(id => !colors.value.has(id)));
watch([() => props.station?.id, () => props.lineId, missingColors], async ([, , missing]) => {
  if (!missing) return;
  try { fallbackLines.value = await loadMetroLineColors(); }
  catch { /* Keep outlines rendered with the available colors. */ }
}, { immediate: true });

const border = computed(() => {
  const outlineColors = [...new Set(lineIds.value.map(id => colors.value.get(id) ?? '#00636a'))];
  return stationBorderStyle(outlineColors.length ? outlineColors : ['#00636a']);
});
</script>

<template>
  <strong class="station-name-badge" :style="border">{{ name }}</strong>
</template>

<style scoped>
.station-name-badge { display: inline-block; justify-self: start; max-width: 100%; padding: 1px 8px; border: 2px solid transparent; border-radius: 7px; overflow-wrap: anywhere; background: linear-gradient(var(--station-name-background, var(--canvas)), var(--station-name-background, var(--canvas))) padding-box, var(--station-border) border-box; }
</style>
