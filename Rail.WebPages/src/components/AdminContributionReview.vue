<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { RouterLink, useRoute } from 'vue-router';
import { adminError, adminRequest, number } from '../services/admin';
import { useNetworkCache } from '../services/network';
import { entranceAccessIcons, platformAccessIcons, type PlatformContribution } from '../services/stationContributions';
import type { StationDetails } from '../services/stationDetails';
import PlatformTrainDiagram from './PlatformTrainDiagram.vue';
import StationEntrancesMap from './StationEntrancesMap.vue';
import StationNameBadge from './StationNameBadge.vue';

interface ReviewStation { id: number; nameFa: string; latitude: number; longitude: number; entranceCount: number; platformCount: number }
interface Votes { mainId: number; acceptCount: number; rejectCount: number; submitterName: string | null }
type Entrance = StationDetails['entrances'][number] & Votes;
type Access = Record<typeof platformAccessIcons[number]['key'], boolean>;
type Position = Votes & Access & Omit<PlatformContribution, 'id'> & {
  configurationId: number; carriageNumber: number; doorNumber: number; targetId: number | null;
  destinationName: string | null; targetLineColor: string | null;
};

const path = '/api/admin/contributions';
const route = useRoute();
const { snapshot } = useNetworkCache();
const networkStations = computed(() => new Map(snapshot.value?.data.stations.map(item => [item.id, item])));
const stations = ref<ReviewStation[]>([]);
const entrances = ref<Entrance[]>([]);
const positions = ref<Position[]>([]);
const selectedId = ref<number>();
const loading = ref(true);
const loadError = ref('');
const decisionError = ref('');
const deciding = ref(false);
const retry = ref(0);
const stationId = computed(() => Number(route.params.stationId));
const configurationId = computed(() => Number(route.params.configurationId ?? 0));
const station = computed(() => stations.value.find(item => item.id === stationId.value));
const reviewingEntrances = computed(() => route.name === 'admin-contribution-entrances');
const reviewingPlatforms = computed(() => route.name === 'admin-contribution-platforms');
const platforms = computed(() => [...new Map(positions.value.map(item => [item.configurationId, item])).values()]);
const activePlatform = computed(() => platforms.value.find(item => item.configurationId === configurationId.value));
const trainPlatform = computed(() => activePlatform.value && { ...activePlatform.value, id: activePlatform.value.configurationId });
const platformItems = computed(() => positions.value.filter(item => item.configurationId === configurationId.value));
const diagramPositions = computed(() => platformItems.value.map(item => ({
  ...item, confirmed: false, hasDestination: true, isOwner: false, canEdit: false, myVote: null,
})));
const entranceMap = computed(() => station.value && { ...station.value, id: String(stationId.value), entrances: entrances.value });
const reviewItems = computed(() => (reviewingEntrances.value
  ? entrances.value.map(item => ({ ...item, title: /^\d+$/.test(item.code) ? `ورودی ${number.format(Number(item.code))}` : 'ورودی بدون شماره',
    subtitle: item.latitude === null || item.longitude === null ? '' : `${item.latitude}, ${item.longitude}`,
    icons: entranceAccessIcons.filter(option => item[option.key] === true) }))
  : platformItems.value.map(item => ({ ...item, title: item.targetId === null ? 'خروج از ایستگاه' : item.destinationName ?? 'مسیر دیگر',
    subtitle: `واگن ${number.format(item.carriageNumber)}، در ${number.format(item.doorNumber)}`,
    icons: platformAccessIcons.filter(option => item[option.key]) }))
).sort((a, b) => (b.acceptCount + b.rejectCount) - (a.acceptCount + a.rejectCount) || a.mainId - b.mainId));

let pageRequest: AbortController | undefined;
watch([() => route.fullPath, retry], async (_, __, onCleanup) => {
  const request = new AbortController();
  pageRequest = request;
  onCleanup(() => request.abort());
  const signal = AbortSignal.any([request.signal, AbortSignal.timeout(20_000)]);
  stations.value = [];
  entrances.value = [];
  positions.value = [];
  loading.value = true;
  deciding.value = false;
  loadError.value = '';
  decisionError.value = '';
  selectedId.value = undefined;
  try {
    const [queue, entranceRows, positionRows] = await Promise.all([
      adminRequest<ReviewStation[]>(path, signal),
      reviewingEntrances.value ? adminRequest<Entrance[]>(`${path}/stations/${stationId.value}/entrances`, signal) : [],
      reviewingPlatforms.value ? adminRequest<Position[]>(`${path}/stations/${stationId.value}/platforms`, signal) : [],
    ]);
    if (request.signal.aborted) return;
    stations.value = queue;
    entrances.value = entranceRows;
    positions.value = positionRows;
  } catch (error) {
    if (!request.signal.aborted) loadError.value = adminError(error);
  } finally { if (!request.signal.aborted) loading.value = false; }
}, { immediate: true });

function highlight(mainId: number) {
  selectedId.value = mainId;
  const item = document.getElementById(`admin-contribution-${mainId}`);
  item?.scrollIntoView({ block: 'center' });
  item?.focus({ preventScroll: true });
}

watch([() => route.query.ticket, loading], ([ticket, isLoading]) => {
  if (isLoading || typeof ticket !== 'string') return;
  const mainId = Number(ticket);
  if (reviewItems.value.some(item => item.mainId === mainId)) highlight(mainId);
}, { flush: 'post' });

async function decide(item: Votes, accept: boolean) {
  const request = pageRequest;
  if (!request || deciding.value) return;
  deciding.value = true;
  decisionError.value = '';
  try {
    await adminRequest(`${path}/${item.mainId}/decision`, AbortSignal.any([request.signal, AbortSignal.timeout(20_000)]), 'PUT', { accept });
    if (request.signal.aborted) return;
    entrances.value = entrances.value.filter(row => row.mainId !== item.mainId);
    positions.value = positions.value.filter(row => row.mainId !== item.mainId);
    if (selectedId.value === item.mainId) selectedId.value = undefined;
  } catch (error) {
    if (!request.signal.aborted) decisionError.value = adminError(error);
  } finally { if (!request.signal.aborted) deciding.value = false; }
}
</script>

<template>
  <RouterLink v-if="route.name === 'admin-contributions'" class="button" :to="{ name: 'admin-contribution-tickets' }">مشاهده تیکت ها</RouterLink>
  <p v-if="loading" role="status">در حال دریافت داده‌ها…</p>
  <div v-else-if="loadError" role="alert">
    <p>{{ loadError }}</p>
    <button class="text-button" type="button" @click="retry++">تلاش دوباره</button>
  </div>
  <template v-else-if="!stationId">
    <p v-if="!stations.length">داده‌ای در انتظار بررسی نیست.</p>
    <RouterLink v-for="entry in stations" :key="entry.id" class="admin-row review-link"
      :to="{ name: 'admin-contribution-station', params: { stationId: entry.id } }">
      <StationNameBadge :name="entry.nameFa" :station="networkStations.get(String(entry.id))" />
      <small>{{ number.format(entry.entranceCount + entry.platformCount) }} مورد</small>
    </RouterLink>
  </template>
  <template v-else>
    <h2 v-if="station"><StationNameBadge :name="station.nameFa" :station="networkStations.get(String(station.id))" /></h2>
    <template v-if="!reviewingEntrances && !reviewingPlatforms">
      <RouterLink v-if="station?.platformCount" class="admin-row review-link" :to="{ name: 'admin-contribution-platforms', params: { stationId } }">
        <strong>سکو</strong><small>{{ number.format(station.platformCount) }} مورد</small>
      </RouterLink>
      <RouterLink v-if="station?.entranceCount" class="admin-row review-link" :to="{ name: 'admin-contribution-entrances', params: { stationId } }">
        <strong>ورودی</strong><small>{{ number.format(station.entranceCount) }} مورد</small>
      </RouterLink>
      <p v-if="!station">داده‌ای در انتظار بررسی نیست.</p>
    </template>
    <template v-else-if="reviewingPlatforms && !configurationId">
      <RouterLink v-for="platform in platforms" :key="platform.configurationId" class="admin-row review-link" :style="{ borderColor: platform.lineColor }"
        :to="{ name: 'admin-contribution-platforms', params: { stationId, configurationId: platform.configurationId } }">
        <strong>به سمت {{ platform.directionNameFa }}</strong><small>{{ platform.lineNameFa }}</small>
      </RouterLink>
      <p v-if="!platforms.length">داده‌ای در انتظار بررسی نیست.</p>
    </template>
    <template v-else>
      <h3 v-if="trainPlatform">{{ trainPlatform.lineNameFa }} · به سمت {{ trainPlatform.directionNameFa }}</h3>
      <StationEntrancesMap v-if="reviewingEntrances && entranceMap && entrances.length" :station="entranceMap" selectable
        @select="code => { const entrance = entrances.find(item => item.code === code); if (entrance) highlight(entrance.mainId); }" />
      <PlatformTrainDiagram v-if="trainPlatform && platformItems.length" :station-id="String(stationId)" :platform="trainPlatform"
        :transfer-platforms="[]" :review-positions="diagramPositions" @review="highlight" />
      <p v-if="decisionError" role="alert">{{ decisionError }}</p>
      <p v-if="!reviewItems.length">داده‌ای در انتظار بررسی نیست.</p>
      <article v-for="item in reviewItems" :id="`admin-contribution-${item.mainId}`" :key="item.mainId" class="admin-callout review-item"
        :class="{ selected: selectedId === item.mainId }" tabindex="-1">
        <div class="admin-heading">
          <strong>{{ item.title }}</strong>
          <div class="decision-buttons">
            <button type="button" class="accept" aria-label="تأیید و انتشار" :disabled="deciding" @click="decide(item, true)">✓</button>
            <button type="button" class="reject" aria-label="رد" :disabled="deciding" @click="decide(item, false)">×</button>
          </div>
        </div>
        <p v-if="item.subtitle">{{ item.subtitle }}</p>
        <div v-if="item.icons.length" class="review-icons">
          <img v-for="access in item.icons" :key="access.key" :src="access.icon" :alt="access.label" :title="access.label" width="26" height="26">
        </div>
        <small>پیشنهاددهنده <bdi>{{ item.submitterName || 'نامشخص' }}</bdi></small>
        <small>{{ number.format(item.acceptCount) }} رأی موافق · {{ number.format(item.rejectCount) }} رأی مخالف</small>
      </article>
    </template>
  </template>
</template>

<style scoped>
.review-link { color: var(--ink); text-decoration: none; }
.review-item { display: grid; gap: 6px; border: 2px solid transparent; }
.review-item.selected { border-color: var(--teal); }
.review-icons, .decision-buttons { display: flex; gap: 6px; }
.decision-buttons button { width: 40px; height: 40px; border: 0; border-radius: 8px; color: white; font-size: 24px; }
.decision-buttons button:disabled { opacity: .6; }
.accept { background: #188448; }
.reject { background: #bd343b; }
</style>
