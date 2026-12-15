<script setup lang="ts">
import { computed, nextTick, ref, useId, watch } from 'vue';
import { RouterLink } from 'vue-router';
import { useMapPreferences } from '../services/mapPreferences';
import type { MetroLine, MetroRoute, Station } from '../services/network';
import type { BoardTrip } from '../services/stationBoard';
import { arrivalLabel, timeLabel, trainLocation } from '../services/stationBoard';
import { tehranDate } from '../services/routeSchedule';
import ReportFlag from './ReportFlag.vue';
import StationNameBadge from './StationNameBadge.vue';

const props = defineProps<{ trip?: BoardTrip; at?: string; route?: MetroRoute; stationId?: string;
  stations: Map<string, Station>; lines?: MetroLine[]; lineColors?: Record<string, string>; stale?: boolean; finished?: boolean;
  loading?: boolean; failed?: boolean }>();
const emit = defineEmits<{ close: []; retry: [] }>();
const { preferences } = useMapPreferences();
const dialog = ref<HTMLDialogElement>();
const titleId = useId();
const body = ref<HTMLElement>();
const name = (id: string) => props.stations.get(id)?.nameFa ?? id;
const segmentDeparture = computed(() => props.trip?.stops.find(stop => stop.stationId === props.trip?.position?.fromStation)?.departureAt);
const segmentArrival = computed(() => props.trip?.stops.find(stop => stop.stationId === props.trip?.position?.toStation)?.arrivalAt);
const rows = computed(() => {
  const trip = props.trip;
  if (!trip) return [];
  const stops = [...(props.route?.stops ?? [])].sort((a, b) => a.sequence - b.sequence);
  const first = stops.findIndex(stop => stop.stationId === trip.stops[0]?.stationId);
  const last = stops.findIndex(stop => stop.stationId === trip.stops.at(-1)?.stationId);
  if (last < first) stops.reverse();
  const orderedRows = first < 0 || last < 0
    ? trip.stops.map(time => ({ stationId: time.stationId, time }))
    : stops.map(stop => ({ stationId: stop.stationId, time: trip.stops.find(time => time.stationId === stop.stationId) }));
  if (preferences.value.showUnbuiltStations) return orderedRows;

  const routeStatuses = new Map(stops.map(stop => [stop.stationId, stop.status]));
  return orderedRows.filter(({ stationId }) => {
    const status = routeStatuses.get(stationId);
    if (status !== undefined && status !== 'operational') return false;
    const station = props.stations.get(stationId);
    return !station || (station.infrastructureStatus === 'operational'
      && station.lines.some(line => line.lineId === trip.lineId && line.isOperational));
  });
});
watch(() => props.trip, async (trip, previous) => {
  await nextTick();
  const element = dialog.value;
  if (!element) return;
  if (!trip) { if (element.open) element.close(); return; }
  const opening = !element.open || trip.id !== previous?.id || trip.serviceDate !== previous?.serviceDate
    || (!!trip.stops.length && !previous?.stops.length);
  if (!element.open) element.showModal();
  if (!opening) return;
  const scrollArea = body.value;
  if (!scrollArea) return;
  const targetId = props.stationId || trip.position?.station || trip.position?.toStation;
  const target = [...scrollArea.querySelectorAll<HTMLElement>('[data-station-id]')]
    .find(row => row.dataset.stationId === targetId);
  if (target) {
    const top = scrollArea.scrollTop + target.getBoundingClientRect().top
      - scrollArea.getBoundingClientRect().top - scrollArea.clientTop
      - (scrollArea.clientHeight - target.offsetHeight) / 2;
    scrollArea.scrollTo({ top: Math.max(0, top), behavior: 'auto' });
  }
}, { immediate: true });
const isPast = (at: string) => Date.parse(at) < Date.parse(props.at ?? '');
</script>

<template>
  <dialog ref="dialog" class="journey" :aria-labelledby="titleId" @close="emit('close')" @click="event => { if (event.target === dialog) dialog?.close(); }">
    <template v-if="trip && at">
      <header>
        <h2 :id="titleId">قطار به سمت {{ name(trip.directionStationId) }}</h2>
        <div class="journey-actions">
          <ReportFlag area="timetable" screen="جزئیات قطار" :context="{
            tripId: trip.id.toString(), routeId: trip.routeId, lineId: trip.lineId.toString(),
            line: lines?.find(line => line.id === trip?.lineId)?.nameFa, stationId,
            station: stationId ? name(stationId) : undefined, direction: name(trip.directionStationId),
            dateTime: `${tehranDate(at)} ${timeLabel(at)}`, detail: trip.serviceDate,
          }" label="گزارش مشکل این قطار" @click.left.exact="dialog?.close()" />
          <button type="button" class="text-button" autofocus @click="dialog?.close()">بستن</button>
        </div>
      </header>
      <div ref="body" class="journey-body">
      <p v-if="loading" role="status">در حال دریافت زمان توقف‌ها…</p>
      <p v-else-if="failed" role="alert">زمان توقف‌ها دریافت نشد. <button class="text-button" type="button" @click="emit('retry')">تلاش دوباره</button></p>
      <p v-else class="position"><strong>{{ !trip.stops.length ? 'زمان توقف‌های این قطار در دسترس نیست' : finished ? 'این قطار به مقصد رسیده است' : trainLocation(trip, name) }}</strong></p>
      <p>موقعیت و زمان‌ها بر اساس برنامه حرکت؛ به‌روزرسانی {{ timeLabel(at) }}</p>
      <p v-if="stale" class="stale" role="status">به‌روزرسانی ممکن نشد؛ این اطلاعات مربوط به آخرین دریافت موفق است.</p>
      <p v-if="!loading && !failed && trip.position?.fromStation && trip.position.toStation" class="segment-times">
        خروج از {{ name(trip.position.fromStation) }}: {{ segmentDeparture ? timeLabel(segmentDeparture) : 'نامشخص' }}؛
        ورود به {{ name(trip.position.toStation) }}: {{ segmentArrival ? timeLabel(segmentArrival) : 'نامشخص' }}
      </p>
      <ol v-if="!loading && !failed" class="journey-stops">
        <li v-for="stop in rows" :key="stop.stationId" :data-station-id="stop.stationId" :class="{ selected: stationId === stop.stationId, current: trip.position?.station === stop.stationId, passed: stop.time && isPast(stop.time.departureAt ?? stop.time.arrivalAt) }">
          <RouterLink class="journey-stop-link"
            :to="{ name: 'specific-station', params: { stationId: stop.stationId }, query: { lineId: trip.lineId } }"
            @click.left.exact="dialog?.close()">
            <StationNameBadge :name="name(stop.stationId)" :station="stations.get(stop.stationId)"
              :line-id="trip.lineId" :lines="lines" :line-colors="lineColors" />
            <small v-if="stationId === stop.stationId">ایستگاه انتخاب‌شده</small>
            <template v-if="stop.time">
              <span>ورود {{ timeLabel(stop.time.arrivalAt) }}<template v-if="stop.time.departureAt"> · خروج {{ timeLabel(stop.time.departureAt) }}</template></span>
              <small v-if="isPast(stop.time.departureAt ?? stop.time.arrivalAt)">عبور کرده</small>
              <small v-else>{{ arrivalLabel(stop.time.arrivalAt, at, stop.time.departureAt) }}</small>
              <small v-if="tehranDate(stop.time.arrivalAt) !== tehranDate(at)">{{ new Intl.DateTimeFormat('fa-IR', { timeZone: 'Asia/Tehran', month: 'short', day: 'numeric' }).format(new Date(stop.time.arrivalAt)) }}</small>
            </template>
            <small v-else>این قطار در این ایستگاه توقف ندارد</small>
          </RouterLink>
        </li>
      </ol>
      </div>
    </template>
  </dialog>
</template>

<style scoped>
.journey-actions { display: flex; flex: none; align-items: center; gap: 8px; }
.journey { width: min(640px, calc(100% - 24px)); max-height: 85dvh; padding: 0; overflow: hidden; border: 1px solid var(--border); border-radius: 22px; background: var(--canvas); color: var(--ink); }
.journey[open] { display: flex; flex-direction: column; }
.journey-body { min-height: 0; overflow-y: auto; overscroll-behavior: contain; padding: 0 24px 24px; }
.journey::backdrop { background: #001c2599; backdrop-filter: blur(4px); }
header { display: flex; flex: none; gap: 16px; align-items: start; justify-content: space-between; padding: 20px 24px 12px; border-bottom: 1px solid var(--border); }
h2 { font-size: 19px; }
header button { flex: none; padding-top: 0; }
.position { color: var(--teal); font-size: 17px; margin-block: 10px; }
p { font-size: 12px; }
.segment-times, .stale { margin-top: 10px; }
.stale { border-inline-start: 3px solid #ca503d; padding-inline-start: 10px; }
.journey-stops { list-style: none; padding: 0; margin: 20px 0 0; }
.journey-stops li { border-inline-start: 3px solid var(--teal); margin-inline-start: 6px; position: relative; }
.journey-stops li::before { content: ''; position: absolute; inset-inline-start: -7px; top: 20px; width: 11px; height: 11px; border-radius: 50%; background: var(--teal); pointer-events: none; }
.journey-stop-link { display: grid; gap: 4px; padding: 12px 18px; color: inherit; text-decoration: none; }
.journey-stops span, .journey-stops small { font-size: 12px; color: var(--muted); }
.journey-stops .current { --station-name-background: var(--active); background: var(--active); border-radius: 10px; }
.journey-stops .selected { outline: 2px solid var(--teal); border-radius: 10px; opacity: 1; }
.journey-stops .passed { opacity: .65; }
</style>
