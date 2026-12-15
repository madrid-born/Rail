<script setup lang="ts">
import { computed, defineAsyncComponent, ref, shallowRef, watch } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import ReportFlag from '../components/ReportFlag.vue';
import EmptyState from '../components/EmptyState.vue';
import StationNameBadge from '../components/StationNameBadge.vue';
import PlatformTrainDiagram from '../components/PlatformTrainDiagram.vue';
import { AuthError, authenticatedFetch } from '../services/auth';
import { useNetworkCache } from '../services/network';
import { isStationClosedForContributions } from '../services/stationContributions';
import type { PlatformContribution } from '../services/stationContributions';

const StationEntranceContribution = defineAsyncComponent(() => import('../components/StationEntranceContribution.vue'));

interface ContributionOptions {
  stationNameFa: string;
  latitude: number;
  longitude: number;
  lineColors?: Record<string, string>;
  platforms: PlatformContribution[];
}

const route = useRoute();
const router = useRouter();
const stationId = computed(() => String(route.params.stationId));
const selectingPlatform = computed(() => route.name === 'station-contribution-platform');
const viewingConfiguration = computed(() => route.name === 'station-contribution-configuration');
const enteringEntrance = computed(() => route.name === 'station-contribution-entrance');
const title = computed(() => selectingPlatform.value || viewingConfiguration.value ? 'اطلاعات سکو'
  : enteringEntrance.value ? 'اطلاعات ورودی' : 'ثبت اطلاعات ایستگاه');
const options = shallowRef<ContributionOptions>();
const configuration = computed(() => options.value?.platforms.find(platform => platform.id === Number(route.params.configurationId)));
const { snapshot } = useNetworkCache();
const stationLineColors = computed(() => {
  if (options.value?.lineColors) return options.value.lineColors;
  const network = snapshot.value?.data;
  const station = network?.stations.find(station => station.id === stationId.value);
  const memberships = new Set(station?.lines.filter(line => line.isOperational).map(line => line.lineId));
  return Object.fromEntries((network?.lines ?? []).filter(line => memberships.has(line.id)
      && (line.infrastructureStatus === undefined || line.infrastructureStatus === 'operational'))
    .map(line => [line.id, line.color]));
});
const stationLineIds = computed(() => Object.keys(stationLineColors.value).map(Number));
const transferPlatforms = computed(() => {
  const current = configuration.value;
  if (!current) return [];
  return options.value?.platforms.filter(platform => !platform.isArrival && (current.routeId !== undefined && platform.routeId !== undefined
    ? platform.routeId !== current.routeId : platform.lineId !== current.lineId)) ?? [];
});
const unavailable = ref(false);
const failed = ref(false);
const retry = ref(0);

watch([stationId, retry], async ([id], _, onCleanup) => {
  const request = new AbortController();
  onCleanup(() => request.abort());
  options.value = undefined;
  unavailable.value = false;
  failed.value = false;
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(id)}/contributions`, {
      signal: AbortSignal.any([request.signal, AbortSignal.timeout(15_000)]),
    });
    if (request.signal.aborted) return;
    if (response.status === 401) throw new AuthError(401);
    if (await isStationClosedForContributions(response)) {
      if (!request.signal.aborted) unavailable.value = true;
      return;
    }
    if (!response.ok) throw new Error('Station contribution request failed.');
    const result: ContributionOptions = await response.json();
    if (!request.signal.aborted) options.value = result;
  } catch (error) {
    if (request.signal.aborted) return;
    if (error instanceof AuthError && error.status === 401) {
      await router.replace({ name: 'login', query: { returnTo: route.fullPath } });
      return;
    }
    failed.value = true;
  }
}, { immediate: true });

function lineColor(color: string) {
  return /^#[\da-f]{6}$/i.test(color) ? color : 'var(--border)';
}
</script>

<template>
  <EmptyState v-if="unavailable" icon="stations" title="ثبت اطلاعات در دسترس نیست" description="در حال حاضر برای این ایستگاه اطلاعات جدید دریافت نمی‌شود.">
    <RouterLink class="button" :to="{ name: 'specific-station', params: { stationId } }">بازگشت به ایستگاه</RouterLink>
  </EmptyState>
  <EmptyState v-else-if="failed" icon="stations" title="اطلاعات دریافت نشد" description="دریافت اطلاعات مشارکت انجام نشد. دوباره تلاش کنید.">
    <button class="button" type="button" @click="retry++">تلاش دوباره</button>
  </EmptyState>
  <p v-else-if="!options" class="card" role="status">در حال دریافت اطلاعات ایستگاه…</p>
  <template v-else>
    <PageHeading :title="title">
      <template #actions>
        <ReportFlag area="station" screen="همکاری در تکمیل داده‌های ایستگاه" :context="{
          stationId, station: options.stationNameFa, detail: title, line: configuration?.lineNameFa,
          lineId: configuration?.lineId.toString(), routeId: configuration?.routeId?.toString(),
          featureIds: configuration?.id.toString(), direction: configuration?.directionNameFa,
        }" label="گزارش اطلاعات نادرست در مشارکت ایستگاه" />
      </template>
      <template #description>
        <RouterLink :to="{ name: 'specific-station', params: { stationId } }">
          <StationNameBadge :name="options.stationNameFa" :line-ids="stationLineIds" :line-colors="stationLineColors" />
        </RouterLink>
      </template>
    </PageHeading>
    <section v-if="selectingPlatform" class="choice-list" aria-label="مسیر و جهت حرکت قطار">
      <p v-if="!options.platforms.length" class="card">برای این ایستگاه مسیر و جهت قطار ثبت نشده است.</p>
      <RouterLink v-for="platform in options.platforms" :key="platform.id" class="card contribution-choice platform-choice"
        :style="{ borderColor: lineColor(platform.lineColor) }"
        :to="{ name: 'station-contribution-configuration', params: { stationId, configurationId: platform.id } }">
        <span class="line-name">{{ platform.lineNameFa }}</span>
        <span>به سمت {{ platform.directionNameFa }}</span>
      </RouterLink>
    </section>
    <template v-else-if="viewingConfiguration">
      <PlatformTrainDiagram v-if="configuration && configuration.carriageCount > 0" :key="`${stationId}/${configuration.id}`"
        :station-id="stationId" :platform="configuration" :transfer-platforms="transferPlatforms" />
      <EmptyState v-else icon="stations" title="اطلاعات قطار در دسترس نیست" description="از فهرست سکوها یک مسیر و جهت را انتخاب کنید.">
        <RouterLink class="button" :to="{ name: 'station-contribution-platform', params: { stationId } }">بازگشت به فهرست سکوها</RouterLink>
      </EmptyState>
    </template>
    <StationEntranceContribution v-else-if="enteringEntrance" :key="stationId" :station-id="stationId"
      :latitude="options.latitude" :longitude="options.longitude" />
    <section v-else class="choice-list" aria-label="نوع اطلاعات">
      <RouterLink class="card contribution-choice" :to="{ name: 'station-contribution-platform', params: { stationId } }">اطلاعات سکو</RouterLink>
      <RouterLink class="card contribution-choice" :to="{ name: 'station-contribution-entrance', params: { stationId } }">اطلاعات ورودی</RouterLink>
    </section>
  </template>
</template>

<style scoped>
.choice-list { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 240px), 1fr)); gap: 12px; }
.contribution-choice { display: grid; align-content: center; gap: 4px; padding: 18px 20px; text-decoration: none; font-weight: 650; }
.contribution-choice:hover { background: var(--active); }
.platform-choice { border-width: 2px; }
.line-name { color: var(--muted); font-size: 13px; }
</style>
