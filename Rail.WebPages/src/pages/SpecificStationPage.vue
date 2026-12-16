<script setup lang="ts">
import { computed, defineAsyncComponent, nextTick, onBeforeUnmount, ref, shallowRef, watch } from 'vue';
import { RouterLink, useRoute } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import FavoriteButton from '../components/FavoriteButton.vue';
import ShareStationButton from '../components/ShareStationButton.vue';
import ReportFlag from '../components/ReportFlag.vue';
import { FavoriteType } from '../services/favorites';
import EmptyState from '../components/EmptyState.vue';
import StationNeighborhood from '../components/StationNeighborhood.vue';
import { apiBase } from '../services/api';
import { timeLabel, tripKey } from '../services/stationBoard';
import type { BoardTrip } from '../services/stationBoard';
import { useStationPage } from '../services/stationPage';
import { useMapPreferences } from '../services/mapPreferences';
import { stationDirectory } from '../services/stationDirectory';

const route = useRoute();
const coordinate = new Intl.NumberFormat('fa-IR', { minimumFractionDigits: 4, maximumFractionDigits: 4 });
const loadTrainJourney = () => import('../components/TrainJourney.vue');
const TrainJourney = defineAsyncComponent(loadTrainJourney);
const StationPlatformDiagrams = defineAsyncComponent(() => import('../components/StationPlatformDiagrams.vue'));
const StationEntrancesMap = defineAsyncComponent(() => import('../components/StationEntrancesMap.vue'));
const { preferences } = useMapPreferences();
const stationId = computed(() => String(route.params.stationId ?? ''));
const requestedLineId = computed(() => {
  const value = route.query.lineId;
  if (typeof value !== 'string' || !/^\d{1,3}$/.test(value)) return;
  const id = Number(value);
  return id > 0 && id <= 255 ? id : undefined;
});
const { page, preview, entering, board, loading, failed, selectedLineId, operationalLines, switchableLines,
  selectedLineOperational, boardFailed, boardLoading, selectLine, refreshBoard, reload } = useStationPage(stationId, requestedLineId);
const details = computed(() => page.value?.station);
const coordinates = computed(() => details.value
  ? `${coordinate.format(details.value.latitude)}, ${coordinate.format(details.value.longitude)}` : '');
const copyStatus = ref('');
let copyTimer: ReturnType<typeof setTimeout>;
function resetCopyStatus() {
  clearTimeout(copyTimer);
  copyStatus.value = '';
}
watch(stationId, resetCopyStatus);
onBeforeUnmount(resetCopyStatus);
async function copyCoordinates() {
  const station = details.value;
  if (!station) return;
  resetCopyStatus();
  try {
    await navigator.clipboard.writeText(`${station.latitude}, ${station.longitude}`);
    if (station !== details.value) return;
    copyStatus.value = 'مختصات کپی شد';
  } catch {
    if (station !== details.value) return;
    copyStatus.value = 'کپی مختصات انجام نشد';
  }
  copyTimer = setTimeout(resetCopyStatus, 2500);
}
const canContribute = computed(() => !!page.value?.needsContribution && selectedLineOperational.value);
const nearbySection = ref<HTMLElement>();
const pickedTrain = shallowRef<BoardTrip>();
const journeyStops = shallowRef<BoardTrip['stops']>();
const journeyLoading = ref(false);
const journeyFailed = ref(false);
const journeyRetry = ref(0);
const tripStopRequests = new Map<string, Promise<BoardTrip['stops']>>();
let stopRequestScope = new AbortController();
const hasPreviewOnlyTrains = computed(() => board.value?.trips.some(trip => !trip.serviceDate) ?? false);

function loadTripStops(trip: BoardTrip) {
  // An older API returns the full board with the station response even when it is omitted by request.
  if (page.value?.board && trip.stops.length) return Promise.resolve(trip.stops);
  const key = tripKey(trip);
  const cached = tripStopRequests.get(key);
  if (cached) return cached;
  const request = fetch(`${apiBase}/api/timetable/trips/${trip.id}/stops?serviceDate=${encodeURIComponent(trip.serviceDate)}`, {
    signal: AbortSignal.any([stopRequestScope.signal, AbortSignal.timeout(15_000)]),
  }).then(async response => {
    if (!response.ok) throw new Error('Trip stops unavailable');
    const stops: BoardTrip['stops'] = await response.json();
    return stops;
  }).catch(error => {
    if (tripStopRequests.get(key) === request) tripStopRequests.delete(key);
    throw error;
  });
  tripStopRequests.set(key, request);
  return request;
}
const selectedTrain = computed(() => {
  const picked = pickedTrain.value;
  if (!picked) return;
  const latest = board.value?.trips.find(trip => tripKey(trip) === tripKey(picked));
  return { ...(latest ?? picked), stops: journeyStops.value ?? [] };
});
const doorGuideSlot = ref<HTMLElement>();
const entrancesSlot = ref<HTMLElement>();
const showDoorGuide = ref(false);
const showEntrances = ref(false);

for (const [slot, visible] of [[doorGuideSlot, showDoorGuide], [entrancesSlot, showEntrances]] as const) {
  watch(slot, (element, _, onCleanup) => {
    if (!element || visible.value) return;
    if (typeof IntersectionObserver === 'undefined') { visible.value = true; return; }
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry?.isIntersecting) return;
      visible.value = true;
      observer.disconnect();
    }, { rootMargin: '360px 0px' });
    observer.observe(element);
    onCleanup(() => observer.disconnect());
  }, { flush: 'post' });
}
const station = computed(() => details.value ?? preview.value?.station);
const info = station;
const stations = computed(() => new Map((page.value?.stations ?? preview.value?.stations ?? []).map(item => [item.id, item])));
const availableLines = computed(() => page.value?.lines ?? preview.value?.lines ?? []);
const selectedLine = computed(() => availableLines.value.find(line => line.id === selectedLineId.value));
const lineColor = computed(() => /^#[\da-f]{6}$/i.test(selectedLine.value?.color ?? '') ? selectedLine.value!.color : 'var(--teal)');
const color = (value: string) => /^#[\da-f]{6}$/i.test(value) ? value : 'var(--teal)';
function buttonTextColor(value: string) {
  if (!/^#[\da-f]{6}$/i.test(value)) return 'var(--canvas)';
  const [red, green, blue] = [1, 3, 5].map(start => parseInt(value.slice(start, start + 2), 16));
  return red! * 299 + green! * 587 + blue! * 114 >= 150000 ? '#102c34' : '#fff';
}
const routes = computed(() => {
  const data = page.value ?? preview.value;
  if (!data) return [];
  const visible = stationDirectory(data, preferences.value.showUnbuiltStations);
  const routeIds = new Set(visible.routes.filter(item => item.lineId === selectedLineId.value
    && item.stops.some(stop => stop.stationId === stationId.value)).map(item => item.id));
  return data.routes.filter(item => routeIds.has(item.id))
    .sort((a, b) => Number(Boolean(a.branchCode)) - Number(Boolean(b.branchCode)));
});
const amenityNames: Record<number, string> = { 1: 'سرویس بهداشتی', 2: 'آسانسور', 3: 'خودپرداز', 4: 'کافی‌شاپ',
  5: 'غذای آماده', 6: 'فروشگاه', 7: 'اینترنت رایگان', 8: 'نمازخانه', 9: 'پارکینگ', 10: 'پلیس' };
const status = (value: string) => value === 'operational' ? 'فعال' : value === 'under_construction' ? 'در حال ساخت' : 'غیرفعال';

watch([stationId, selectedLineId], () => {
  pickedTrain.value = undefined;
  stopRequestScope.abort();
  stopRequestScope = new AbortController();
  tripStopRequests.clear();
});
onBeforeUnmount(() => stopRequestScope.abort());
watch(stationId, () => { showDoorGuide.value = false; showEntrances.value = false; });
watch([page, board, boardLoading], ([details, liveBoard, refreshing]) => {
  if (!details || !liveBoard || refreshing || liveBoard.stationId !== stationId.value
    || liveBoard.lineId !== selectedLineId.value || hasPreviewOnlyTrains.value) return;
  const currentKeys = new Set(liveBoard.trips.map(tripKey));
  if (pickedTrain.value) currentKeys.add(tripKey(pickedTrain.value));
  for (const key of tripStopRequests.keys()) {
    if (!currentKeys.has(key)) tripStopRequests.delete(key);
  }
  if (liveBoard.trips.length) void loadTrainJourney().catch(() => undefined);
  for (const trip of liveBoard.trips) {
    void loadTripStops(trip).catch(() => undefined);
  }
}, { flush: 'post' });
watch([pickedTrain, journeyRetry], async ([trip], _, onCleanup) => {
  journeyStops.value = undefined;
  journeyFailed.value = false;
  journeyLoading.value = !!trip;
  if (!trip) return;
  let active = true;
  onCleanup(() => { active = false; });
  try {
    const stops = await loadTripStops(trip);
    if (active) journeyStops.value = stops;
  } catch { if (active) journeyFailed.value = true; }
  finally { if (active) journeyLoading.value = false; }
});
watch(canContribute, async (visible, wasVisible) => {
  if (!visible || wasVisible || window.scrollY === 0) return;
  const section = nearbySection.value;
  if (!section) return;
  const bounds = section.getBoundingClientRect();
  const visibleContent = document.elementFromPoint(bounds.left + bounds.width / 2, Math.max(0, bounds.top) + 1);
  const anchor = visibleContent && section.contains(visibleContent) ? visibleContent : section;
  const previousTop = anchor.getBoundingClientRect().top;
  const id = stationId.value;

  await nextTick();
  if (stationId.value !== id || nearbySection.value !== section || !canContribute.value) return;
  // The browser may already have compensated through scroll anchoring.
  const shift = anchor.isConnected
    ? anchor.getBoundingClientRect().top - previousTop
    : section.getBoundingClientRect().top - bounds.top;
  if (Math.abs(shift) >= 0.5) window.scrollBy({ top: shift, behavior: 'instant' });
});
</script>

<template>
  <div v-if="loading && !station" class="card station-placeholder" role="status">
    <span class="loading-rail" :class="{ entering }" aria-hidden="true"></span>
    <p v-if="entering">در حال آماده‌سازی ایستگاه…</p>
    <p v-else>آخرین دریافت: در حال دریافت اطلاعات، لطفاً منتظر بمانید.</p>
  </div>
  <EmptyState v-else-if="failed && !station" icon="stations" title="اطلاعات دریافت نشد" description="اتصال اینترنت را بررسی کنید و دوباره تلاش کنید.">
    <button class="button" type="button" @click="reload">تلاش دوباره</button>
  </EmptyState>
  <EmptyState v-else-if="!station" icon="stations" title="ایستگاه پیدا نشد" description="از فهرست ایستگاه‌ها یک ایستگاه را انتخاب کنید." />
  <template v-else>
    <PageHeading class="station-heading" :title="station.nameFa" :description="station.nameEn" :color="lineColor">
      <template v-if="station.id === stationId" #actions>
        <div class="station-actions">
          <ReportFlag area="station" screen="جزئیات ایستگاه" :context="{
            stationId, station: station.nameFa, lineId: selectedLineId?.toString(), line: selectedLine?.nameFa,
          }" label="گزارش اطلاعات نادرست ایستگاه" />
          <FavoriteButton v-if="/^[1-9]\d*$/.test(stationId)" :key="stationId"
            :target="{ favoriteType: FavoriteType.Station, itemId: Number(stationId) }" />
          <ShareStationButton :key="`share-${stationId}-${selectedLineId}`" :station-id="stationId"
            :line-id="selectedLineId" :station-name="station.nameFa" />
        </div>
      </template>
    </PageHeading>
    <section v-if="canContribute" class="card contribution" aria-labelledby="contribution-title">
      <h2 id="contribution-title">در ثبت اطلاعات این ایستگاه به کمک شما نیاز داریم</h2>
      <RouterLink class="button" :to="{ name: 'station-contribution', params: { stationId } }">
        ثبت اطلاعات و دریافت امتیاز
      </RouterLink>
    </section>
    <section ref="nearbySection" class="card nearby" :class="{ entering }" :style="{ '--line-color': lineColor }" :aria-busy="loading" aria-labelledby="nearby-title">
      <h2 id="nearby-title" aria-live="polite">{{ selectedLine?.nameFa }} · ایستگاه‌های اطراف</h2>
      <div v-if="switchableLines.length" class="line-picker">
        <button v-for="line in switchableLines" :key="line.id" type="button" class="line-switch" :disabled="loading"
          :style="{ backgroundColor: color(line.color), color: buttonTextColor(line.color) }" @click="selectLine(line.id)">
          تغییر به خط {{ line.id }}
        </button>
      </div>
      <p v-if="selectedLineOperational" class="help">زمان ورود و موقعیت قطارها بر اساس برنامه حرکت است. برای دیدن موقعیت و زمان رسیدن به تمام ایستگاه‌ها، قطار را انتخاب کنید.</p>
      <p v-if="selectedLineOperational" class="help" role="status" aria-live="polite">
        آخرین دریافت:
        <template v-if="loading && !entering">در حال دریافت اطلاعات، لطفاً منتظر بمانید.</template>
        <template v-else-if="loading">در حال به‌روزرسانی اطلاعات…</template>
        <template v-else-if="board">{{ timeLabel(board.requestedAt) }} · به‌روزرسانی هر ۳۰ ثانیه</template>
        <template v-else>—</template>
      </p>
      <div v-if="failed" class="notice" role="status">
        <p>اطلاعات تازه دریافت نشد؛ اطلاعات قبلی نمایش داده می‌شود.</p>
        <button class="text-button" type="button" @click="reload">تلاش دوباره</button>
      </div>
      <div v-if="selectedLineOperational && boardFailed" class="notice" role="status">
        <p>{{ board ? 'به‌روزرسانی قطارها ممکن نشد؛ زمان‌ها و موقعیت‌ها مربوط به آخرین دریافت موفق است.' : 'زمان ورود و موقعیت قطارها در دسترس نیست.' }}</p>
        <button class="text-button" type="button" :disabled="boardLoading" @click="refreshBoard">تلاش دوباره</button>
      </div>
      <p v-else-if="selectedLineOperational && !loading && !board" class="notice" role="status">در حال دریافت موقعیت و زمان ورود قطارها…</p>
      <p v-if="!routes.length">مسیری برای این ایستگاه در خط انتخاب‌شده ثبت نشده است.</p>
      <section v-for="item in routes" :key="item.id" class="route-section">
        <h3 v-if="routes.length > 1">{{ item.branchCode ? 'مسیر انشعابی' : 'مسیر اصلی' }}</h3>
        <StationNeighborhood :route="item" :station-id="stationId" :stations="stations" :show-service="selectedLineOperational"
          :lines="availableLines" :line-colors="page?.lineColors"
          :board="selectedLineOperational ? board : undefined" :pending="loading || hasPreviewOnlyTrains || (!board && boardLoading)" @select-train="pickedTrain = $event" />
        <div v-if="selectedLineOperational && item.stops.some(stop => stop.stationId === stationId && stop.status === 'operational')"
          class="today-trains-action">
          <RouterLink class="line-switch today-trains-link" :style="{ backgroundColor: lineColor, color: buttonTextColor(lineColor) }"
            :to="{ name: 'route-today-trains', params: { routeId: item.id } }">مشاهده قطارهای امروز</RouterLink>
        </div>
      </section>
    </section>
    <TrainJourney v-if="selectedTrain" :trip="selectedTrain" :at="board?.requestedAt" :route="routes.find(item => item.id === selectedTrain?.routeId)"
      :station-id="stationId" :stations="stations" :lines="availableLines" :line-colors="page?.lineColors"
      :stale="boardFailed" :loading="journeyLoading" :failed="journeyFailed" @retry="journeyRetry++" @close="pickedTrain = undefined" />
    <div :key="`doors-${stationId}`" ref="doorGuideSlot" class="station-section-slot">
      <StationPlatformDiagrams v-if="showDoorGuide" :station-id="stationId"
        :line-id="selectedLineId" :can-contribute="canContribute" />
    </div>
    <div v-if="details" :key="`entrances-${stationId}`" ref="entrancesSlot" class="station-section-slot">
      <StationEntrancesMap v-if="showEntrances" :station="details" :can-contribute="canContribute" />
    </div>
    <section class="card details" aria-labelledby="details-title">
      <h2 id="details-title">دربارهٔ ایستگاه</h2>
      <dl>
        <div><dt>نام فارسی</dt><dd>{{ info?.nameFa }}</dd></div>
        <div><dt>نام انگلیسی</dt><dd lang="en" dir="ltr">{{ info?.nameEn }}</dd></div>
        <div><dt>وضعیت ایستگاه</dt><dd>{{ status(info?.infrastructureStatus ?? '') }}</dd></div>
        <div v-if="operationalLines.length"><dt>خطوط فعال این ایستگاه</dt><dd class="station-lines"><span v-for="line in operationalLines" :key="line.id" :style="{ borderColor: line.color }">{{ line.nameFa }}</span></dd></div>
        <div v-if="details">
          <dt>مختصات جغرافیایی</dt>
          <dd class="coordinates">
            <button type="button" class="available" dir="ltr" :aria-label="`کپی مختصات ${coordinates}`"
              title="کپی مختصات" @click="copyCoordinates">{{ coordinates }}</button>
            <small role="status">{{ copyStatus }}</small>
          </dd>
        </div>
      </dl>
      <template v-if="details">
        <h3>امکانات</h3>
        <ul v-if="details.amenities.length" class="amenities">
          <li v-for="amenity in details.amenities" :key="amenity.type" :class="{ available: amenity.isAvailable === true, unavailable: amenity.isAvailable === false }">
            <strong>{{ amenityNames[amenity.type] ?? 'سایر امکانات' }}</strong>
            <span>{{ amenity.isAvailable == null ? 'نامشخص' : amenity.isAvailable ? 'موجود' : 'ناموجود' }}</span>
          </li>
        </ul>
        <p v-else>اطلاعات امکانات این ایستگاه هنوز ثبت نشده است.</p>
      </template>
    </section>
  </template>
</template>

<style scoped>
.station-heading :deep(h1) { font-size: clamp(26px, 3.6vw, 36px); overflow-wrap: anywhere; }
.station-actions {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-top: 20px;
  margin-inline-end: max(0px, calc((100vw - 1120px) / 2 + 32px - clamp(8px, 1.2vw, 16px)));
}
.station-actions :deep(.favorite-action) { margin-top: 0; }
@media (max-width: 600px) {
  .station-actions { margin-inline-end: max(0px, calc(20px - clamp(8px, 1.2vw, 16px))); }
}
.contribution { display: grid; justify-items: start; margin-block-end: 22px; }
.contribution h2 { font-size: 17px; margin: 0; }
.contribution .button { justify-self: stretch; text-align: center; }
.line-picker { display: grid; gap: 14px; margin-block: 12px 20px; }
.line-switch { display: flex; width: 100%; align-items: center; justify-content: center; text-align: center; min-height: 46px; padding: 10px 18px; border: 0; border-radius: 12px; font-weight: 600; }
.line-switch:hover { filter: brightness(.95); }
.today-trains-action { padding-block-start: 24px; }
.today-trains-link { text-decoration: none; }
.nearby { border-top: 4px solid var(--line-color); }
.entering :deep(.neighborhood) { animation: station-entrance 2s ease-out both; }
.entering :deep(.rails) { transform-origin: top; animation: rail-entrance 2s ease-out both; }
.station-placeholder { display: grid; justify-items: center; gap: 20px; min-height: 180px; }
.loading-rail { display: block; width: min(260px, 80%); height: 4px; background: var(--teal); border-radius: 4px; }
.loading-rail.entering { transform-origin: right; animation: rail-entrance-horizontal 2s ease-out both; }
@keyframes station-entrance { from { opacity: .25; transform: translateY(12px); } to { opacity: 1; transform: translateY(0); } }
@keyframes rail-entrance { from { transform: scaleY(0); } to { transform: scaleY(1); } }
@keyframes rail-entrance-horizontal { from { transform: scaleX(0); } to { transform: scaleX(1); } }
@media (prefers-reduced-motion: reduce) { .entering :deep(.neighborhood), .entering :deep(.rails), .loading-rail.entering { animation: none; } }
.details { margin-top: 22px; }
.station-section-slot { min-height: 1px; }
.help, .notice { font-size: 12px; }
.notice { margin-top: 12px; }
.route-section + .route-section { border-top: 1px solid var(--border); margin-top: 16px; }
h3 { font-size: 16px; margin: 24px 0 12px; }
dl { margin: 0; }
dl > div { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 12px; padding-block: 12px; border-bottom: 1px solid var(--border); }
dt { color: var(--muted); }
dd { margin: 0; overflow-wrap: anywhere; }
.station-lines { display: flex; flex-wrap: wrap; gap: 12px; }
.station-lines span, .coordinates button { border: 2px solid var(--border); border-radius: 10px; padding: 4px 10px; }
.coordinates { text-align: center; }
.coordinates button { background: transparent; color: inherit; font: inherit; cursor: pointer; }
.coordinates button:hover, .coordinates button:active { background: var(--active); }
.coordinates small { display: block; color: var(--ink); }
.amenities { list-style: none; padding: 0; margin: 0; display: grid; gap: 12px; }
.amenities { grid-template-columns: repeat(auto-fit, minmax(min(100%, max(100px, calc((100% - 12px) / 2))), 1fr)); }
.amenities li { border: 1px solid var(--border); border-radius: 14px; padding: 14px; }
.amenities li { overflow-wrap: anywhere; }
.amenities span { display: block; font-size: 12px; color: var(--muted); }
.available { border-color: #269554 !important; border-width: 2px !important; }
.unavailable { border-color: #d14b4b !important; border-width: 2px !important; }
</style>
