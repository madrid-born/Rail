<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import type { Map as MapLibreMap, Marker } from 'maplibre-gl';
import { AuthError, authenticatedFetch } from '../services/auth';
import type { MapPoint } from '../services/journey';
import { normalizeDateDigits as normalizeDigits } from '../services/jalaliDate';
import { installMapLongPress } from '../services/mapLongPress';
import { isStationClosedForContributions } from '../services/stationContributions';
import escalatorIn from '../assets/escalator-in.svg';
import escalatorOut from '../assets/escalator-out.svg';
import stairs from '../assets/stairs.svg';
import elevator from '../assets/elevator.svg';

const props = defineProps<{ stationId: string; latitude: number; longitude: number }>();
const router = useRouter();
const route = useRoute();
const container = ref<HTMLDivElement>();
const point = ref<MapPoint>();
const entranceNumber = ref('');
const mapLoading = ref(true);
const mapFailed = ref(false);
const saving = ref(false);
const saved = ref(false);
const error = ref('');
const accessOptions = [
  { key: 'escalatorIn', label: 'پله برقی به خیابان', icon: escalatorIn },
  { key: 'escalatorOut', label: 'پله برقی از خیابان', icon: escalatorOut },
  { key: 'stairs', label: 'پله', icon: stairs },
  { key: 'elevator', label: 'آسانسور', icon: elevator },
] as const;
type AccessKey = typeof accessOptions[number]['key'];
type PendingEntrance = Record<AccessKey, boolean | null> & {
  id: number; mainId: number; number: number | null; latitude: number | null; longitude: number | null;
  isOwner: boolean; myVote: boolean | null;
};
const access = ref<Record<AccessKey, boolean>>({ escalatorIn: false, escalatorOut: false, stairs: false, elevator: false });
const pending = ref<PendingEntrance[]>([]);
const pendingLoading = ref(false);
const pendingFailed = ref(false);
const numberFormat = new Intl.NumberFormat('fa-IR', { useGrouping: false });
let pendingRequest: AbortController | undefined;
const votingId = ref<number>();
const selectedEntranceId = ref<number>();
const voteError = ref('');
let voteRequest: AbortController | undefined;
let pendingPins: Marker[] = [];
let drawPendingPins: (() => void) | undefined;
let map: MapLibreMap | undefined;
let entrancePin: Marker | undefined;
let longPress: ReturnType<typeof installMapLongPress> | undefined;
let loadTimeout: ReturnType<typeof setTimeout> | undefined;
let request: AbortController | undefined;
let mapAttempt = 0;

async function loadPending() {
  pendingRequest?.abort();
  const current = new AbortController();
  pendingRequest = current;
  pendingLoading.value = true;
  pendingFailed.value = false;
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/entrances`, {
      signal: AbortSignal.any([current.signal, AbortSignal.timeout(15_000)]),
    });
    if (!response.ok) throw new Error('Pending entrances unavailable');
    const entries: PendingEntrance[] = await response.json();
    if (!current.signal.aborted) pending.value = entries;
  } catch {
    if (!current.signal.aborted) pendingFailed.value = true;
  } finally {
    if (!current.signal.aborted) pendingLoading.value = false;
  }
}

function entranceLabel(entrance: PendingEntrance) {
  return entrance.number === null ? 'ورودی بدون شماره' : `ورودی ${numberFormat.format(entrance.number)}`;
}

async function vote(entrance: PendingEntrance, accept: boolean) {
  if (entrance.isOwner || votingId.value !== undefined) return;
  const current = new AbortController();
  voteRequest = current;
  votingId.value = entrance.mainId;
  voteError.value = '';
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/entrances/${entrance.mainId}/vote`, {
      method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ accept }),
      signal: AbortSignal.any([current.signal, AbortSignal.timeout(15_000)]),
    });
    if (response.status === 401) throw new AuthError(401);
    if (!response.ok) throw new Error('Entrance vote failed');
    if (!current.signal.aborted) entrance.myVote = accept;
  } catch (cause) {
    if (current.signal.aborted) return;
    if (cause instanceof AuthError && cause.status === 401) {
      await router.replace({ name: 'login', query: { returnTo: route.fullPath } });
      return;
    }
    voteError.value = 'ثبت رأی انجام نشد. دوباره تلاش کنید.';
    void loadPending();
  } finally { votingId.value = undefined; }
}

watch(pending, () => drawPendingPins?.());

function clearMap() {
  clearTimeout(loadTimeout);
  longPress?.dispose();
  entrancePin?.remove();
  for (const pin of pendingPins) pin.remove();
  pendingPins = [];
  drawPendingPins = undefined;
  map?.remove();
  map = undefined;
}

async function openMap() {
  const attempt = ++mapAttempt;
  clearMap();
  mapLoading.value = true;
  mapFailed.value = false;
  function fail() {
    if (attempt !== mapAttempt || !mapLoading.value) return;
    clearTimeout(loadTimeout);
    mapLoading.value = false;
    mapFailed.value = true;
  }

  try {
    const { sdk, createMapStyle, mapBounds } = await import('../services/map');
    const style = await createMapStyle();
    if (attempt !== mapAttempt || !container.value) return;
    const center: MapPoint = [props.longitude, props.latitude];
    const activeMap = new sdk.Map({ container: container.value, style, center, zoom: 17.5, minZoom: 15, maxZoom: 20,
      maxBounds: mapBounds, dragRotate: false, touchPitch: false });
    map = activeMap;
    activeMap.touchZoomRotate.disableRotation();
    activeMap.addControl(new sdk.NavigationControl({ showCompass: false }), 'top-left');
    const stationPin = new sdk.Marker({ color: '#00636a' }).setLngLat(center);
    stationPin.getElement().setAttribute('aria-label', 'موقعیت ایستگاه');
    const marker = new sdk.Marker({ color: '#d15b43' });
    marker.getElement().setAttribute('aria-label', 'موقعیت پیشنهادی ورودی');
    entrancePin = marker;
    if (point.value) marker.setLngLat(point.value).addTo(activeMap);
    drawPendingPins = () => {
      if (pending.value.length) stationPin.remove();
      else stationPin.addTo(activeMap);
      for (const pin of pendingPins) pin.remove();
      pendingPins = [];
      for (const entrance of pending.value) {
        if (entrance.longitude === null || entrance.latitude === null) continue;
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'pending-entrance-pin';
        button.textContent = entrance.number === null ? '•' : numberFormat.format(entrance.number);
        button.setAttribute('aria-label', entranceLabel(entrance));
        button.addEventListener('click', () => {
          selectedEntranceId.value = entrance.mainId;
          const entry = document.getElementById(`pending-entrance-${entrance.mainId}`);
          entry?.scrollIntoView({ block: 'center' });
          entry?.focus({ preventScroll: true });
        });
        pendingPins.push(new sdk.Marker({ element: button }).setLngLat([entrance.longitude, entrance.latitude]).addTo(activeMap));
      }
    };
    drawPendingPins();

    function selectPoint(coordinate: MapPoint) {
      if (mapLoading.value || mapFailed.value || saving.value) return;
      saved.value = false;
      point.value = coordinate;
      marker.setLngLat(coordinate).addTo(activeMap);
      error.value = '';
    }

    const canvas = activeMap.getCanvas();
    canvas.setAttribute('aria-label', 'نقشهٔ ایستگاه. برای انتخاب مرکز نقشه، کلید ورود را فشار دهید.');
    canvas.addEventListener('keydown', event => {
      if (event.key === 'Enter') { event.preventDefault(); selectPoint(activeMap.getCenter().toArray()); }
    });
    longPress = installMapLongPress(canvas, pixel => selectPoint(activeMap.unproject(pixel).wrap().toArray()));
    activeMap.on('dragstart', () => longPress?.cancel());
    activeMap.on('zoomstart', () => longPress?.cancel());
    activeMap.once('load', () => {
      clearTimeout(loadTimeout);
      mapLoading.value = false;
      mapFailed.value = false;
    });
    loadTimeout = setTimeout(fail, 25_000);
  } catch { fail(); }
}

function updateEntranceNumber(event: Event) {
  const input = event.target as HTMLInputElement;
  const number = normalizeDigits(input.value);
  if (/^[0-9]{0,10}$/.test(number) && Number(number) <= 2_147_483_647) entranceNumber.value = number;
  if (input.value !== entranceNumber.value) input.value = entranceNumber.value;
}

async function save() {
  if (!point.value || saving.value || saved.value) return;
  const [longitude, latitude] = point.value;
  const savingRequest = new AbortController();
  request = savingRequest;
  saving.value = true;
  error.value = '';
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/entrances`, {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ latitude, longitude, number: entranceNumber.value === '' ? null : Number(entranceNumber.value), ...access.value }),
      signal: AbortSignal.any([savingRequest.signal, AbortSignal.timeout(15_000)]),
    });
    if (savingRequest.signal.aborted) return;
    if (response.status === 401) throw new AuthError(401);
    if (response.status === 409) error.value = 'این شماره برای یکی از ورودی‌های این ایستگاه ثبت شده است. شماره دیگری وارد کنید یا آن را خالی بگذارید.';
    else if (await isStationClosedForContributions(response)) error.value = 'در حال حاضر برای این ایستگاه اطلاعات جدید دریافت نمی‌شود.';
    else if (response.ok) {
      saved.value = true;
      point.value = undefined;
      entrancePin?.remove();
      entranceNumber.value = '';
      access.value = { escalatorIn: false, escalatorOut: false, stairs: false, elevator: false };
      void loadPending();
    }
    else throw new Error('Entrance submission failed.');
  } catch (cause) {
    if (savingRequest.signal.aborted) return;
    if (cause instanceof AuthError && cause.status === 401) {
      await router.replace({ name: 'login', query: { returnTo: route.fullPath } });
      return;
    }
    error.value = 'ثبت ورودی انجام نشد. دوباره تلاش کنید.';
  } finally { saving.value = false; }
}

onMounted(() => { void openMap(); void loadPending(); });
onBeforeUnmount(() => { mapAttempt++; clearMap(); request?.abort(); pendingRequest?.abort(); voteRequest?.abort(); });
</script>

<template>
  <section class="card entrance-contribution" aria-label="ثبت موقعیت ورودی">
    <p>برای مشخص کردن موقعیت ورودی، محل آن را روی نقشه لمس کنید و نگه دارید.</p>
    <div ref="container" class="entrance-map" :aria-busy="mapLoading"></div>
    <p v-if="mapLoading" role="status">در حال بارگذاری نقشه…</p>
    <div v-else-if="mapFailed">
      <p role="alert">نقشه بارگذاری نشد. دوباره تلاش کنید.</p>
      <button class="button" type="button" @click="openMap">تلاش دوباره</button>
    </div>
    <div v-if="saved" class="save-status">
      <p role="status">اطلاعات ورودی ثبت شد و در انتظار بررسی است. برای ثبت ورودی دیگری، محل آن را روی نقشه لمس کنید و نگه دارید.</p>
      <RouterLink class="button" :to="{ name: 'specific-station', params: { stationId } }">بازگشت به ایستگاه</RouterLink>
    </div>
    <form v-else-if="point" class="entrance-form" @submit.prevent="save">
      <label for="entrance-number">شماره ورودی (اختیاری)</label>
      <input id="entrance-number" :value="entranceNumber" type="text" inputmode="numeric" dir="ltr"
        :disabled="saving" @input="updateEntranceNumber">
      <fieldset class="entrance-access" :disabled="saving">
        <legend>راه‌های دسترسی ورودی</legend>
        <label v-for="option in accessOptions" :key="option.key" class="entrance-access-option">
          <input v-model="access[option.key]" type="checkbox">
          <img :src="option.icon" width="32" height="32" alt="">
          <span>{{ option.label }}</span>
        </label>
      </fieldset>
      <p v-if="error" role="alert">{{ error }}</p>
      <button class="button" type="submit" :disabled="saving">{{ saving ? 'در حال ثبت…' : 'ثبت ورودی' }}</button>
    </form>
    <section aria-labelledby="pending-entrances-title">
      <h2 id="pending-entrances-title">ورودی‌های در انتظار بررسی</h2>
      <p v-if="pendingLoading" role="status">در حال دریافت ورودی‌ها…</p>
      <p v-else-if="pendingFailed" role="status">ورودی‌ها دریافت نشدند. <button class="text-button" type="button" @click="loadPending">تلاش دوباره</button></p>
      <p v-else-if="!pending.length">ورودی در انتظار بررسی نیست.</p>
      <p v-if="voteError" role="alert">{{ voteError }}</p>
      <ul v-if="pending.length" class="pending-entrances">
        <li v-for="entrance in pending" :id="`pending-entrance-${entrance.mainId}`" :key="entrance.mainId" tabindex="-1"
          :class="{ 'selected-entrance': selectedEntranceId === entrance.mainId }"
          :aria-current="selectedEntranceId === entrance.mainId ? 'true' : undefined">
          <div class="pending-heading">
            <strong>{{ entranceLabel(entrance) }}</strong>
            <div class="entrance-votes" :class="{ 'own-votes': entrance.isOwner }">
              <button v-if="entrance.isOwner || entrance.myVote !== true" type="button" class="accept-vote" aria-label="تأیید" :disabled="entrance.isOwner || votingId !== undefined" @click="vote(entrance, true)">✓</button>
              <button v-if="entrance.isOwner || entrance.myVote !== false" type="button" class="reject-vote" aria-label="رد" :disabled="entrance.isOwner || votingId !== undefined" @click="vote(entrance, false)">×</button>
            </div>
          </div>
          <div v-if="entrance.latitude !== null && entrance.longitude !== null" dir="ltr">{{ entrance.latitude }}, {{ entrance.longitude }}</div>
          <div class="pending-access">
            <template v-for="option in accessOptions" :key="option.key">
              <img v-if="entrance[option.key]" :src="option.icon" :alt="option.label" :title="option.label" width="24" height="24">
            </template>
          </div>
        </li>
      </ul>
    </section>
  </section>
</template>

<style scoped>
.entrance-contribution { display: grid; gap: 12px; }
.entrance-map { min-width: 0; height: clamp(260px, 52vh, 500px); border: 1px solid var(--border); border-radius: 16px; overflow: hidden; }
.entrance-form { display: grid; max-width: 420px; gap: 8px; }
.entrance-form label { font-weight: 600; }
.entrance-form input[type="text"] { width: 100%; min-height: 46px; border: 1px solid var(--border); border-radius: 12px; padding: 8px 12px; background: var(--canvas); color: var(--ink); }
.entrance-form .button { justify-self: start; }
.entrance-access { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 130px), 1fr)); gap: 8px; min-width: 0; border: 0; margin: 0; padding: 0; }
.entrance-access-option { display: grid; justify-items: center; gap: 6px; text-align: center; padding: 8px; border: 1px solid var(--border); border-radius: 12px; cursor: pointer; }
.entrance-access-option:has(input:checked) { border-color: var(--teal); background: var(--active); }
.entrance-access-option input { justify-self: start; accent-color: var(--teal); }
.pending-entrances { display: grid; gap: 8px; list-style: none; padding: 0; }
.pending-entrances li { padding: 10px; border: 1px dashed var(--border); border-radius: 12px; }
.pending-entrances .selected-entrance { border: 2px solid var(--teal); padding: 9px; background: var(--active); }
.pending-access { display: flex; gap: 4px; margin-block-start: 4px; }
.pending-heading { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.entrance-votes { display: flex; gap: 8px; }
.entrance-votes button { width: 36px; height: 36px; border: 0; border-radius: 8px; color: white; font-size: 24px; }
.accept-vote { background: #188448; }
.reject-vote { background: #bd343b; }
.entrance-votes button:disabled { opacity: .6; }
.entrance-votes.own-votes button { background: #666f73; }
.entrance-map :deep(.pending-entrance-pin) { min-width: 28px; min-height: 28px; padding: 2px 5px; border: 2px solid white; border-radius: 50%; background: #7650a2; color: white; font-size: 16px; font-weight: 700; cursor: pointer; }
</style>
