<script setup lang="ts">
import { LngLat } from 'maplibre-gl';
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { RouterLink } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import ReportFlag from '../components/ReportFlag.vue';
import StationNameBadge from '../components/StationNameBadge.vue';
import { apiBase } from '../services/api';
import { currentPosition } from '../services/mapLocation';
import { normalizeStationSearch, stationSearchWords } from '../services/stationSearch';

interface ContributionStation {
  id: string; nameFa: string; nameEn: string; latitude: number; longitude: number;
  lines: { id: number; nameFa: string; color: string }[];
}
const stations = ref<ContributionStation[]>([]);
const query = ref('');
const visibleCount = ref(10);
watch(query, () => { visibleCount.value = 10; });
const location = ref<LngLat>();
const locating = ref(true);
const loading = ref(true);
const failed = ref(false);
const lifetime = new AbortController();
const collator = new Intl.Collator('fa-IR');
const meters = new Intl.NumberFormat('fa-IR', { maximumFractionDigits: 0 });
const kilometers = new Intl.NumberFormat('fa-IR', { maximumFractionDigits: 1 });
const sortedStations = computed(() => stations.value.map(station => ({
  ...station,
  lineIds: station.lines.map(line => line.id),
  lineColors: Object.fromEntries(station.lines.map(line => [line.id, line.color])),
  distance: location.value?.distanceTo(new LngLat(station.longitude, station.latitude)),
})).sort((a, b) => (a.distance ?? 0) - (b.distance ?? 0)
  || collator.compare(a.nameFa, b.nameFa) || collator.compare(a.id, b.id)));
const visibleStations = computed(() => {
  const words = stationSearchWords(query.value);
  if (!words.length) return sortedStations.value;
  return sortedStations.value.filter(station => {
    const names = [station.nameFa, station.nameEn].map(normalizeStationSearch);
    return words.every(word => names.some(name => name.includes(word) || name.replaceAll(' ', '').includes(word)));
  });
});

function distanceLabel(distance?: number) {
  if (distance === undefined) return locating.value ? 'در حال محاسبه فاصله…' : 'فاصله محاسبه نشد';
  return distance < 1_000 ? `${meters.format(distance)} متر` : `${kilometers.format(distance / 1_000)} کیلومتر`;
}

async function loadStations() {
  loading.value = true;
  failed.value = false;
  try {
    const response = await fetch(`${apiBase}/api/stations/contribution-candidates`, {
      signal: AbortSignal.any([lifetime.signal, AbortSignal.timeout(15_000)]),
    });
    if (!response.ok) throw new Error('Station list unavailable');
    stations.value = await response.json();
  } catch {
    if (!lifetime.signal.aborted) failed.value = true;
  } finally { loading.value = false; }
}

async function locate() {
  try {
    const point = await currentPosition();
    if (!lifetime.signal.aborted && Array.isArray(point)) location.value = LngLat.convert(point);
  } catch { /* The list falls back to alphabetical order. */ }
  finally { locating.value = false; }
}

onMounted(() => { void loadStations(); void locate(); });
onBeforeUnmount(() => lifetime.abort());
</script>

<template>
  <PageHeading title="جمع آوری داده">
    <template #actions>
      <ReportFlag area="station" screen="فهرست ایستگاه‌های مشارکت" :context="{ query: query.trim() }"
        label="گزارش اطلاعات نادرست فهرست مشارکت" />
    </template>
  </PageHeading>
  <form role="search" @submit.prevent>
    <input v-model="query" class="station-search" type="search" aria-label="نام ایستگاه" placeholder="جستجوی ایستگاه" autocomplete="off" spellcheck="false">
  </form>
  <p v-if="loading" role="status">در حال دریافت ایستگاه‌ها…</p>
  <div v-else-if="failed" role="status">
    <p>فهرست ایستگاه‌ها دریافت نشد.</p>
    <button class="button" type="button" @click="loadStations">تلاش دوباره</button>
  </div>
  <p v-else-if="!sortedStations.length">در حال حاضر ایستگاهی برای همکاری در دسترس نیست.</p>
  <p v-else-if="!visibleStations.length" role="status">ایستگاهی پیدا نشد.</p>
  <ul v-else class="station-options">
    <li v-for="station in visibleStations.slice(0, visibleCount)" :key="station.id">
      <RouterLink class="card station-option" :to="{ name: 'station-contribution', params: { stationId: station.id } }">
        <div class="station-summary">
          <StationNameBadge :name="station.nameFa" :line-ids="station.lineIds" :line-colors="station.lineColors" />
          <small>{{ distanceLabel(station.distance) }}</small>
        </div>
        <span class="station-lines">
          <span v-for="line in station.lines" :key="line.id" class="station-line" :style="{ borderColor: line.color }">{{ line.nameFa }}</span>
        </span>
      </RouterLink>
    </li>
  </ul>
  <button v-if="!loading && !failed && visibleCount < visibleStations.length" class="button load-more" type="button" @click="visibleCount += 10">نمایش بیشتر</button>
</template>

<style scoped>
.station-options { display: grid; gap: 10px; list-style: none; padding: 0; }
.load-more { display: block; margin: 16px auto 0; }
.station-search { width: 100%; min-height: 48px; padding-inline: 14px; border: 1px solid var(--border); border-radius: 14px; background: var(--surface); color: var(--ink); font: inherit; }
.station-option { display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: center; gap: 10px; padding: 14px 18px; text-decoration: none; }
.station-summary { display: grid; gap: 4px; }
.station-lines { display: flex; flex-wrap: wrap; justify-content: end; gap: 5px; max-width: 108px; }
.station-line { padding: 2px 6px; border: 1px solid var(--border); border-radius: 6px; font-size: 12px; white-space: nowrap; }
.station-option:hover { border-color: var(--teal); }
.station-option small { color: var(--muted); }
</style>
