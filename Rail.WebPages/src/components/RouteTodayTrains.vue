<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue';
import { apiBase } from '../services/api';
import type { MetroRoute, Station } from '../services/network';
import { dailyTrainJourney, dailyTrains, dailyTrainStatus, tehranDate } from '../services/routeSchedule';
import type { DailyTrain, RouteDailySchedule } from '../services/routeSchedule';
import { timeLabel } from '../services/stationBoard';
import StationNameBadge from './StationNameBadge.vue';
import TrainJourney from './TrainJourney.vue';

const props = defineProps<{
  route: MetroRoute;
  stations: Map<string, Station>;
  workingStops: MetroRoute['stops'];
}>();
const now = ref(Date.now());
const date = computed(() => tehranDate(now.value));
const schedule = shallowRef<RouteDailySchedule>();
const loading = ref(false);
const failed = ref(false);
const retry = ref(0);
const selected = shallowRef<DailyTrain>();
const directionsOpen = ref({ forward: true, backward: true });
type Direction = keyof typeof directionsOpen.value;
const name = (id: string) => props.stations.get(id)?.nameFa ?? props.route.stops.find(stop => stop.stationId === id)?.nameFa ?? id;
function trainLocation(train: DailyTrain): { text: string; stations: string[] } {
  const status = dailyTrainStatus(train, now.value);
  if (status === 'finished') return { text: 'به مقصد رسیده', stations: [] };
  if (status === 'upcoming') return { text: 'هنوز حرکت نکرده', stations: [] };
  const position = dailyTrainJourney(train, props.route, now.value).position;
  if (position?.station) return { text: 'در', stations: [position.station] };
  if (position?.fromStation && position.toStation)
    return { text: 'بین', stations: [position.fromStation, position.toStation] };
  return { text: 'موقعیت نامشخص', stations: [] };
}

const today = computed(() => schedule.value?.date === date.value ? schedule.value : undefined);
const trains = computed(() => today.value ? dailyTrains(today.value, props.route).map(train => ({
  ...train,
  time: timeLabel(train.trip.departureAt),
})).sort((a, b) => a.departure - b.departure || a.trip.id - b.trip.id) : []);
const directions = computed(() => (['forward', 'backward'] as const).map(direction => {
  const forward = direction === 'forward';
  const terminal = forward ? props.workingStops.at(-1) : props.workingStops[0];
  return { direction, terminal, trains: trains.value.filter(train => train.forward === forward)
    .map(train => ({ ...train, location: trainLocation(train) })) };
}));
const journey = computed(() => selected.value && dailyTrainJourney(selected.value, props.route, now.value));
const finished = computed(() => selected.value && dailyTrainStatus(selected.value, now.value) === 'finished');
const updateTime = () => { if (document.visibilityState === 'visible') now.value = Date.now(); };

async function toggleDirection(direction: Direction, event: Event) {
  const details = event.currentTarget as HTMLDetailsElement;
  directionsOpen.value[direction] = details.open;
  if (!details.open) return;
  updateTime();
  await nextTick();
  const body = details.querySelector<HTMLElement>('.direction-body');
  const active = body?.querySelector<HTMLElement>('.active-train');
  if (body && active && details.open) {
    body.scrollTop += active.getBoundingClientRect().top - body.getBoundingClientRect().top - 4;
  }
}

let timer: ReturnType<typeof setInterval> | undefined;
onMounted(() => {
  document.addEventListener('visibilitychange', updateTime);
  timer = setInterval(updateTime, 15_000);
});
onUnmounted(() => {
  document.removeEventListener('visibilitychange', updateTime);
  clearInterval(timer);
});
watch([date, retry], async (_, __, onCleanup) => {
  selected.value = undefined;
  loading.value = true;
  failed.value = false;
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 20_000);
  let current = true;
  onCleanup(() => { current = false; clearTimeout(timeout); controller.abort(); });
  try {
    const response = await fetch(`${apiBase}/api/timetable/routes/${encodeURIComponent(props.route.id)}/today`,
      { signal: controller.signal, headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`Route timetable HTTP ${response.status}`);
    const result: RouteDailySchedule = await response.json();
    if (result.date !== date.value || !Array.isArray(result.patterns) || !Array.isArray(result.trips))
      throw new Error('Invalid route timetable');
    if (current) schedule.value = result;
  } catch {
    if (current) failed.value = true;
  } finally {
    clearTimeout(timeout);
    if (current) loading.value = false;
  }
}, { immediate: true });
</script>

<template>
  <div class="today-panel">
    <p v-if="loading" role="status">در حال دریافت برنامهٔ حرکت…</p>
    <div v-else-if="failed" role="alert">
      <p>برنامهٔ حرکت دریافت نشد.</p>
      <button type="button" class="text-button" @click="retry++">تلاش دوباره</button>
    </div>
    <template v-else-if="today">
      <details v-for="direction in directions" :key="direction.direction" class="direction"
        :open="directionsOpen[direction.direction]"
        @toggle="toggleDirection(direction.direction, $event)">
        <summary>به سمت <StationNameBadge v-if="direction.terminal" :name="name(direction.terminal.stationId)"
          :station="stations.get(direction.terminal.stationId)" :line-id="route.lineId" /></summary>
        <div v-if="directionsOpen[direction.direction]" class="direction-body">
          <p v-if="!direction.trains.length">امروز قطاری در این جهت برنامه‌ریزی نشده است.</p>
          <ul v-else class="train-list">
            <li v-for="train in direction.trains" :key="train.trip.id">
              <button type="button" class="train-button" :class="{ 'active-train': dailyTrainStatus(train, now) === 'active' }"
                @click="selected = train">
                <time :datetime="train.trip.departureAt">{{ train.time }}</time>
                <span class="trip-title">
                  {{ train.location.text }}
                  <template v-for="(stationId, index) in train.location.stations" :key="index">
                    <span v-if="index > 0"> و </span>
                    <StationNameBadge :name="name(stationId)" :station="stations.get(stationId)" :line-id="route.lineId" />
                  </template>
                  <small v-if="train.pattern.isExpress">تندرو</small>
                </span>
                <time v-if="train.arrival !== undefined" :datetime="new Date(train.arrival).toISOString()">{{ timeLabel(new Date(train.arrival).toISOString()) }}</time>
                <span v-else class="arrival-unknown" aria-label="زمان رسیدن نامشخص">—</span>
              </button>
            </li>
          </ul>
        </div>
      </details>
    </template>
  </div>
  <TrainJourney :trip="journey" :at="new Date(now).toISOString()" :route="route" :stations="stations"
    :finished="finished" @close="selected = undefined" />
</template>

<style scoped>
.today-panel { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); align-items: start; gap: 12px; }
.today-panel > :is(p, [role="alert"]) { grid-column: 1 / -1; }
.today-panel p { margin: 0; color: var(--muted); font-size: 13px; }
.direction { border: 1px solid var(--border); border-radius: 12px; background: var(--surface); }
.direction summary { cursor: pointer; min-height: 44px; padding: 10px 12px; font-weight: 600; }
.direction-body { display: grid; gap: 8px; max-height: 20rem; overflow-y: auto; padding: 0 10px 10px; }
.train-list { list-style: none; padding: 0; margin: 0; }
.train-list li + li { border-top: 1px solid var(--border); }
.train-button { display: grid; grid-template-columns: minmax(4ch, auto) minmax(0, 1fr) minmax(4ch, auto); align-items: center; gap: 2px 8px; width: 100%; min-height: 44px; padding: 6px 8px; border: 2px solid transparent; border-radius: 6px; color: var(--ink); background: transparent; text-align: start; font-size: 13px; }
.trip-title { text-align: right; }
.trip-title :deep(.station-name-badge), summary :deep(.station-name-badge) { padding: 0 4px; border-width: 1px; border-radius: 5px; }
.train-button time:last-child, .arrival-unknown { text-align: end; }
.train-button.active-train { margin-block: 3px; border-color: var(--line-color); border-radius: 10px; }
.train-button:hover { background: var(--active); }
.train-button time { font-weight: 700; font-variant-numeric: tabular-nums; min-width: 4ch; }
.train-button small { margin-inline-start: auto; color: var(--muted); }
@media (max-width: 600px) {
  .today-panel { grid-template-columns: minmax(0, 1fr); }
}
</style>
