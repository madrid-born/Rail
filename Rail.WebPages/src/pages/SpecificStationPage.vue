<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { RouterLink, useRoute } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import EmptyState from '../components/EmptyState.vue';
import StationNeighborhood from '../components/StationNeighborhood.vue';
import TrainJourney from '../components/TrainJourney.vue';
import StationPlatformDiagrams from '../components/StationPlatformDiagrams.vue';
import { timeLabel, tripKey } from '../services/stationBoard';
import type { BoardTrip } from '../services/stationBoard';
import { useStationPage } from '../services/stationPage';

const route = useRoute();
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
const selectedTrainKey = ref<string>();
const selectedTrain = computed(() => board.value?.trips.find(trip => tripKey(trip) === selectedTrainKey.value));
function selectTrain(trip: BoardTrip) { selectedTrainKey.value = tripKey(trip); }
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
const routes = computed(() => (page.value?.routes ?? preview.value?.routes ?? []).filter(item => item.lineId === selectedLineId.value
  && item.stops.some(stop => stop.stationId === stationId.value))
  .sort((a, b) => Number(Boolean(a.branchCode)) - Number(Boolean(b.branchCode))));
const amenityNames: Record<number, string> = { 1: 'سرویس بهداشتی', 2: 'آسانسور', 3: 'خودپرداز', 4: 'کافی‌شاپ',
  5: 'غذای آماده', 6: 'فروشگاه', 7: 'اینترنت رایگان', 8: 'نمازخانه', 9: 'پارکینگ', 10: 'پلیس' };
const status = (value: string) => value === 'operational' ? 'فعال' : value === 'under_construction' ? 'در حال ساخت' : 'غیرفعال';

watch([stationId, selectedLineId], () => { selectedTrainKey.value = undefined; });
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
    <PageHeading class="station-heading" :title="station.nameFa" :description="station.nameEn" :color="lineColor" />
    <section v-if="page?.needsContribution && selectedLineOperational" class="card contribution" aria-labelledby="contribution-title">
      <h2 id="contribution-title">در ثبت اطلاعات این ایستگاه به کمک شما نیاز داریم</h2>
      <RouterLink class="button" :to="{ name: 'station-contribution', params: { stationId } }">
        ثبت اطلاعات و دریافت امتیاز
      </RouterLink>
    </section>
    <section class="card nearby" :class="{ entering }" :style="{ '--line-color': lineColor }" :aria-busy="loading" aria-labelledby="nearby-title">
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
          :board="selectedLineOperational ? board : undefined" :pending="loading || !page || boardLoading" @select-train="selectTrain" />
      </section>
    </section>
    <TrainJourney :trip="selectedTrain" :at="board?.requestedAt" :route="routes.find(item => item.id === selectedTrain?.routeId)"
      :station-id="stationId" :stations="stations" :lines="availableLines" :line-colors="page?.lineColors"
      :stale="boardFailed" @close="selectedTrainKey = undefined" />
    <StationPlatformDiagrams :key="stationId" :station-id="stationId" :line-id="selectedLineId" />
    <section class="card details" :class="info?.infrastructureStatus === 'operational' ? 'available' : 'unavailable'" aria-labelledby="details-title">
      <h2 id="details-title">دربارهٔ ایستگاه</h2>
      <dl>
        <div><dt>نام فارسی</dt><dd>{{ info?.nameFa }}</dd></div>
        <div><dt>نام انگلیسی</dt><dd lang="en" dir="ltr">{{ info?.nameEn }}</dd></div>
        <div><dt>وضعیت ایستگاه</dt><dd>{{ status(info?.infrastructureStatus ?? '') }}</dd></div>
        <div v-if="operationalLines.length"><dt>خطوط فعال این ایستگاه</dt><dd class="station-lines"><span v-for="line in operationalLines" :key="line.id" class="available">{{ line.nameFa }}</span></dd></div>
        <div v-if="details"><dt>مختصات جغرافیایی</dt><dd dir="ltr">{{ details.latitude }}, {{ details.longitude }}</dd></div>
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
        <h3>ورودی‌ها</h3>
        <ul v-if="details.entrances.length" class="entrances">
          <li v-for="entrance in details.entrances" :key="entrance.code">
            <strong>ورودی <span dir="ltr">{{ entrance.code }}</span></strong>
            <p>پله‌برقی به سمت خیابان: {{ entrance.escalatorUp == null ? 'نامشخص' : entrance.escalatorUp ? 'دارد' : 'ندارد' }}</p>
            <p>پله‌برقی به سمت ایستگاه: {{ entrance.escalatorDown == null ? 'نامشخص' : entrance.escalatorDown ? 'دارد' : 'ندارد' }}</p>
            <p v-if="entrance.latitude !== null && entrance.longitude !== null" dir="ltr">{{ entrance.latitude }}, {{ entrance.longitude }}</p>
          </li>
        </ul>
        <p v-else>اطلاعات ورودی‌های این ایستگاه هنوز ثبت نشده است.</p>
      </template>
    </section>
  </template>
</template>

<style scoped>
.station-heading :deep(h1) { font-size: clamp(26px, 3.6vw, 36px); overflow-wrap: anywhere; }
.contribution { display: grid; justify-items: start; margin-block-end: 22px; }
.contribution h2 { font-size: 17px; margin: 0; }
.contribution .button { justify-self: center; text-align: center; }
.line-picker { display: grid; gap: 14px; margin-block: 12px 20px; }
.line-switch { display: flex; width: 100%; align-items: center; justify-content: center; text-align: center; min-height: 46px; padding: 10px 18px; border: 0; border-radius: 12px; font-weight: 600; }
.line-switch:hover { filter: brightness(.95); }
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
.help, .notice { font-size: 12px; }
.notice { margin-top: 12px; }
.route-section + .route-section { border-top: 1px solid var(--border); margin-top: 16px; }
h3 { font-size: 16px; margin: 24px 0 12px; }
dl { margin: 0; }
dl > div { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 12px; padding-block: 12px; border-bottom: 1px solid var(--border); }
dt { color: var(--muted); }
dd { margin: 0; overflow-wrap: anywhere; }
.station-lines { display: flex; flex-wrap: wrap; gap: 12px; }
.station-lines span { border: 2px solid var(--border); border-radius: 10px; padding: 4px 10px; }
.amenities, .entrances { list-style: none; padding: 0; margin: 0; display: grid; gap: 12px; }
.amenities { grid-template-columns: repeat(auto-fit, minmax(min(100%, max(100px, calc((100% - 12px) / 2))), 1fr)); }
.amenities li, .entrances li { border: 1px solid var(--border); border-radius: 14px; padding: 14px; }
.amenities li { overflow-wrap: anywhere; }
.amenities span { display: block; font-size: 12px; color: var(--muted); }
.available { border-color: #269554 !important; border-width: 2px !important; }
.unavailable { border-color: #d14b4b !important; border-width: 2px !important; }
</style>
