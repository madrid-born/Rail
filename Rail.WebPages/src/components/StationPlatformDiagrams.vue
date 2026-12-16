<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { RouterLink } from 'vue-router';
import PlatformTrainDiagram from './PlatformTrainDiagram.vue';
import StationNameBadge from './StationNameBadge.vue';
import { apiBase } from '../services/api';
import { platformAccessIcons, type PlatformContribution } from '../services/stationContributions';

const props = defineProps<{ stationId: string; lineId?: number; canContribute?: boolean }>();
type DiagramProps = InstanceType<typeof PlatformTrainDiagram>['$props'];
const entries = ref<{ platform: PlatformContribution; positions: NonNullable<DiagramProps['confirmedPositions']> }[]>([]);
const failed = ref(false);
const loading = ref(true);
const retry = ref(0);
const legendOrder = ['stairs', 'elevator', 'escalatorOut', 'escalatorIn'];
const accessLegend = [...platformAccessIcons].sort((a, b) => legendOrder.indexOf(a.key) - legendOrder.indexOf(b.key)).map(access => {
  if (access.key === 'escalatorIn') return { ...access, label: `${access.label} (پله برقی به خیابان)` };
  if (access.key === 'escalatorOut') return { ...access, label: `${access.label} (پله برقی از خیابان)` };
  return access;
});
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
  return [...routes.entries()]
    .filter(([, platforms]) => platforms.some(entry => entry.positions.length > 0))
    .map(([id, platforms]) => ({ id, platforms: platforms.sort((a, b) => Number(b.platform.towardHigherSequence) - Number(a.platform.towardHigherSequence)) }));
});
watch([() => props.stationId, retry], async ([id], _, onCleanup) => {
  const controller = new AbortController();
  onCleanup(() => controller.abort());
  entries.value = [];
  loading.value = true;
  failed.value = false;
  try {
    const response = await fetch(`${apiBase}/api/stations/${encodeURIComponent(id)}/contributions/confirmed-platforms`, { signal: controller.signal });
    if (!response.ok) throw new Error('Unable to load platform diagrams');
    const result = await response.json();
    if (!controller.signal.aborted) entries.value = result;
  } catch { if (!controller.signal.aborted) failed.value = true; }
  finally { if (!controller.signal.aborted) loading.value = false; }
}, { immediate: true });
</script>

<template>
  <section class="card station-platforms" aria-labelledby="station-platforms-title">
    <h2 id="station-platforms-title">راهنمای درهای قطار</h2>
    <p v-if="loading" role="status">در حال دریافت راهنمای درهای قطار…</p>
    <p v-else-if="failed" role="status">راهنمای درهای قطار دریافت نشد. <button class="text-button" type="button" @click="retry++">تلاش دوباره</button></p>
    <p v-else-if="!groups.length">اطلاعات درهای قطار هنوز ثبت نشده است.</p>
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
    <aside v-if="groups.length" class="access-legend" aria-labelledby="platform-access-legend-title">
      <h3 id="platform-access-legend-title">راهنمای نمادها</h3>
      <ul>
        <li v-for="access in accessLegend" :key="access.key">
          <img :src="access.icon" width="24" height="24" alt="">
          <span>{{ access.label }}</span>
        </li>
      </ul>
    </aside>
    <RouterLink v-if="canContribute && !loading && !failed && !groups.length" class="button contribute-link"
      :to="{ name: 'station-contribution-platform', params: { stationId } }">ثبت اطلاعات</RouterLink>
  </section>
</template>

<style scoped>
.station-platforms { margin-block-start: 22px; padding-inline: clamp(8px, 1.2vw, 16px); }
.contribute-link { display: flex; width: fit-content; margin: 12px auto 0; }
.platform-pair { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); direction: ltr; padding-block-start: 28px; }
.route-pair + .route-pair { margin-block-start: 28px; }
.shared-endpoint { display: grid; justify-items: center; gap: 7px; padding-block: 7px; }
.shared-endpoint :deep(.station-name-badge) { justify-self: center; font-size: 11px; padding: 2px 5px; }
.shared-dots { display: grid; gap: 3px; }
.shared-dots i { width: 2px; height: 2px; border-radius: 50%; background: var(--line-color); }
.access-legend { margin-block-start: 16px; padding-block-start: 12px; border-block-start: 1px solid var(--border); }
.access-legend h3 { margin: 0 0 8px; font-size: 15px; }
.access-legend ul { display: grid; gap: 8px; list-style: none; margin: 0; padding: 0; }
.access-legend li { display: flex; align-items: center; gap: 8px; font-size: 13px; }
.compact-platform :deep(.platform-layout) { max-width: none; margin-block-start: 0; }
.compact-platform :deep(.station-name-badge) { font-size: 11px; padding: 2px 5px; }
.compact-platform :deep(.continuation) { gap: 3px; }
.compact-platform :deep(.continuation i) { width: 2px; height: 2px; }
</style>
