<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import PlatformTrainDiagram from './PlatformTrainDiagram.vue';
import StationNameBadge from './StationNameBadge.vue';
import type { PlatformContribution } from '../services/stationContributions';

const props = defineProps<{ stationId: string; lineId?: number }>();
type DiagramProps = InstanceType<typeof PlatformTrainDiagram>['$props'];
const entries = ref<{ platform: PlatformContribution; positions: NonNullable<DiagramProps['confirmedPositions']> }[]>([]);
const failed = ref(false);
const retry = ref(0);
const groups = computed(() => {
  const routes = new Map<number, typeof entries.value>();
  for (const entry of entries.value) {
    if (props.lineId !== undefined && entry.platform.lineId !== props.lineId) continue;
    if (!entry.platform.carriageCount) continue;
    const key = entry.platform.routeId ?? entry.platform.lineId;
    const group = routes.get(key) ?? [];
    group.push(entry);
    routes.set(key, group);
  }
  return [...routes.entries()].map(([id, platforms]) => ({ id, platforms: platforms.sort((a, b) => Number(b.platform.towardHigherSequence) - Number(a.platform.towardHigherSequence)) }));
});
watch([() => props.stationId, retry], async ([id], _, onCleanup) => {
  const controller = new AbortController();
  onCleanup(() => controller.abort());
  entries.value = [];
  failed.value = false;
  try {
    const response = await fetch(`/api/stations/${encodeURIComponent(id)}/contributions/confirmed-platforms`, { signal: controller.signal });
    if (!response.ok) throw new Error('Unable to load platform diagrams');
    const result = await response.json();
    if (!controller.signal.aborted) entries.value = result;
  } catch { if (!controller.signal.aborted) failed.value = true; }
}, { immediate: true });
</script>

<template>
  <section v-if="groups.length || failed" class="card station-platforms" aria-labelledby="station-platforms-title">
    <h2 id="station-platforms-title">راهنمای درهای قطار</h2>
    <p v-if="failed" role="status">راهنمای درهای قطار دریافت نشد. <button class="text-button" type="button" @click="retry++">تلاش دوباره</button></p>
    <div v-for="group in groups" :key="group.id" class="route-pair" :style="{ '--line-color': group.platforms[0]!.platform.lineColor }">
      <div class="shared-endpoint">
        <StationNameBadge :name="group.platforms[0]!.platform.towardHigherSequence ? group.platforms[0]!.platform.originNameFa : group.platforms[0]!.platform.directionNameFa" :line-id="group.platforms[0]!.platform.lineId" :line-colors="{ [group.platforms[0]!.platform.lineId]: group.platforms[0]!.platform.lineColor }" />
        <span class="shared-dots" aria-hidden="true"><i></i><i></i><i></i></span>
      </div>
    <div class="platform-pair">
      <div v-for="(entry, index) in group.platforms" :key="entry.platform.id" class="compact-platform">
        <PlatformTrainDiagram :station-id="stationId" :platform="entry.platform" :transfer-platforms="entries.map(item => item.platform)" :confirmed-positions="entry.positions" :details-left="index === 0" hide-terminals />
      </div>
    </div>
      <div class="shared-endpoint">
        <span class="shared-dots" aria-hidden="true"><i></i><i></i><i></i></span>
        <StationNameBadge :name="group.platforms[0]!.platform.towardHigherSequence ? group.platforms[0]!.platform.directionNameFa : group.platforms[0]!.platform.originNameFa" :line-id="group.platforms[0]!.platform.lineId" :line-colors="{ [group.platforms[0]!.platform.lineId]: group.platforms[0]!.platform.lineColor }" />
      </div>
    </div>
  </section>
</template>

<style scoped>
.station-platforms { margin-block-start: 22px; padding-inline: clamp(8px, 1.2vw, 16px); }
.platform-pair { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); direction: ltr; padding-block-start: 28px; }
.route-pair + .route-pair { margin-block-start: 28px; }
.shared-endpoint { display: grid; justify-items: center; gap: 7px; padding-block: 7px; }
.shared-endpoint :deep(.station-name-badge) { justify-self: center; font-size: 11px; padding: 2px 5px; }
.shared-dots { display: grid; gap: 3px; }
.shared-dots i { width: 2px; height: 2px; border-radius: 50%; background: var(--line-color); }
.compact-platform :deep(.platform-layout) { max-width: none; margin-block-start: 0; }
.compact-platform :deep(.station-name-badge) { font-size: 11px; padding: 2px 5px; }
.compact-platform :deep(.continuation) { gap: 3px; }
.compact-platform :deep(.continuation i) { width: 2px; height: 2px; }
</style>
