<script lang="ts">
const kilometers = new Intl.NumberFormat('fa-IR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
</script>

<script setup lang="ts">
import { computed } from 'vue';
import { useNetworkCache, type Station } from '../services/network';
import { findSegment, hasStationCoordinates, trackLengthKm } from '../services/metroGraph';

const props = defineProps<{ routeId: string; from: Station | undefined; to: Station | undefined }>();
const { snapshot } = useNetworkCache();
const distance = computed(() => {
  const { from, to, routeId } = props;
  if (!snapshot.value || !from || !to) return;
  const segment = findSegment(snapshot.value.data, routeId, from.id, to.id);
  if (segment) return kilometers.format(trackLengthKm(segment.coordinates));
  if (!hasStationCoordinates(from) || !hasStationCoordinates(to)) return;
  return kilometers.format(trackLengthKm([[from.longitude, from.latitude], [to.longitude, to.latitude]]));
});
</script>

<template>
  <span v-if="distance" class="distance" dir="ltr">{{ distance }} <span>km</span></span>
</template>

<style scoped>
.distance { position: absolute; pointer-events: none; background: var(--surface); color: var(--ink);
  padding: 2px; border-radius: 4px; white-space: nowrap; text-align: center;
  font-weight: 600; font-size: 12px; line-height: 1.1; }
.distance span { font-size: 10px; color: var(--muted); }
</style>
