<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import type { Map as MapLibreMap, Marker } from 'maplibre-gl';
import { AuthError, authenticatedFetch } from '../services/auth';
import type { MapPoint } from '../services/journey';
import { normalizeDateDigits as normalizeDigits } from '../services/jalaliDate';
import { installMapLongPress } from '../services/mapLongPress';
import { isStationClosedForContributions } from '../services/stationContributions';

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
let map: MapLibreMap | undefined;
let entrancePin: Marker | undefined;
let longPress: ReturnType<typeof installMapLongPress> | undefined;
let loadTimeout: ReturnType<typeof setTimeout> | undefined;
let request: AbortController | undefined;
let mapAttempt = 0;

function clearMap() {
  clearTimeout(loadTimeout);
  longPress?.dispose();
  entrancePin?.remove();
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
    const stationPin = new sdk.Marker({ color: '#00636a' }).setLngLat(center).addTo(activeMap);
    stationPin.getElement().setAttribute('aria-label', 'موقعیت ایستگاه');
    const marker = new sdk.Marker({ color: '#d15b43' });
    marker.getElement().setAttribute('aria-label', 'موقعیت پیشنهادی ورودی');
    entrancePin = marker;
    if (point.value) marker.setLngLat(point.value).addTo(activeMap);

    function selectPoint(coordinate: MapPoint) {
      if (mapLoading.value || mapFailed.value || saving.value || saved.value) return;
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
      body: JSON.stringify({ latitude, longitude, number: entranceNumber.value === '' ? null : Number(entranceNumber.value) }),
      signal: AbortSignal.any([savingRequest.signal, AbortSignal.timeout(15_000)]),
    });
    if (savingRequest.signal.aborted) return;
    if (response.status === 401) throw new AuthError(401);
    if (response.status === 409) error.value = 'این شماره برای یکی از ورودی‌های این ایستگاه ثبت شده است. شماره دیگری وارد کنید یا آن را خالی بگذارید.';
    else if (await isStationClosedForContributions(response)) error.value = 'در حال حاضر برای این ایستگاه اطلاعات جدید دریافت نمی‌شود.';
    else if (response.ok) saved.value = true;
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

onMounted(openMap);
onBeforeUnmount(() => { mapAttempt++; clearMap(); request?.abort(); });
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
      <p role="status">اطلاعات ورودی ثبت شد و در انتظار بررسی است.</p>
      <RouterLink class="button" :to="{ name: 'specific-station', params: { stationId } }">بازگشت به ایستگاه</RouterLink>
    </div>
    <form v-else-if="point" class="entrance-form" @submit.prevent="save">
      <label for="entrance-number">شماره ورودی (اختیاری)</label>
      <input id="entrance-number" :value="entranceNumber" type="text" inputmode="numeric" dir="ltr"
        :disabled="saving" @input="updateEntranceNumber">
      <p v-if="error" role="alert">{{ error }}</p>
      <button class="button" type="submit" :disabled="saving">{{ saving ? 'در حال ثبت…' : 'ثبت ورودی' }}</button>
    </form>
  </section>
</template>

<style scoped>
.entrance-contribution { display: grid; gap: 12px; }
.entrance-map { min-width: 0; height: clamp(260px, 52vh, 500px); border: 1px solid var(--border); border-radius: 16px; overflow: hidden; }
.entrance-form { display: grid; max-width: 420px; gap: 8px; }
.entrance-form label { font-weight: 600; }
.entrance-form input { width: 100%; min-height: 46px; border: 1px solid var(--border); border-radius: 12px; padding: 8px 12px; background: var(--canvas); color: var(--ink); }
.entrance-form .button { justify-self: start; }
</style>
