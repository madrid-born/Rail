<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref, watch } from 'vue';
import { RouterLink } from 'vue-router';
import type { Map as MapLibreMap } from 'maplibre-gl';
import type { StationDetails } from '../services/stationDetails';
import { entranceAccessIcons } from '../services/stationContributions';

const props = defineProps<{ station: Pick<StationDetails, 'id' | 'latitude' | 'longitude' | 'entrances'>;
  canContribute?: boolean; selectable?: boolean }>();
const emit = defineEmits<{ select: [code: string] }>();
type Entrance = StationDetails['entrances'][number];
const container = ref<HTMLDivElement>();
const loading = ref(false);
const failed = ref(false);
const selectedEntranceCode = ref<string>();
const selectedEntrance = computed(() => props.station.entrances.find(entrance => entrance.code === selectedEntranceCode.value));
const mappedEntrances = computed(() => props.station.entrances.filter(entrance =>
  entrance.longitude !== null && entrance.latitude !== null));
const unlocatedEntrances = computed(() => props.station.entrances.filter(entrance =>
  entrance.longitude === null || entrance.latitude === null));
const numberFormat = new Intl.NumberFormat('fa-IR', { useGrouping: false });
let map: MapLibreMap | undefined;
let attempt = 0;
let loadTimeout: ReturnType<typeof setTimeout> | undefined;

function displayCode(code: string) {
  if (!code.trim() || /^ورودی-[0-9a-f]{32}$/i.test(code)) return '00';
  return /^\d+$/.test(code) ? numberFormat.format(Number(code)) : code;
}

function availableAccess(entrance: Entrance) {
  return entranceAccessIcons.filter(option => entrance[option.key] === true);
}

function markerIcons(entrance: Entrance) {
  const icons = document.createElement('div');
  icons.className = 'entrance-icons';
  for (const option of availableAccess(entrance)) {
    const icon = document.createElement('img');
    icon.src = option.icon;
    icon.alt = option.label;
    icons.append(icon);
  }
  return icons;
}

type Box = { left: number; top: number; right: number; bottom: number };

function overlap(a: Box, b: Box) {
  return Math.max(0, Math.min(a.right, b.right) - Math.max(a.left, b.left))
    * Math.max(0, Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top));
}

function positionIcons(viewport: Box, markers: { pin: HTMLElement; icons: HTMLElement }[]) {
  const pinned = markers.map(({ pin, icons }) => ({ pin: pin.getBoundingClientRect(), icons }));
  const occupied: Box[] = pinned.map(({ pin }) => pin);
  const gap = 4;
  for (const { pin, icons } of pinned) {
    const width = icons.offsetWidth;
    const height = icons.offsetHeight;
    if (!width || !height || !overlap(pin, viewport)) continue;
    const centerX = pin.left + (pin.width - width) / 2;
    const centerY = pin.top + (pin.height - height) / 2;
    const candidates = [
      { side: 'left', left: pin.left - width - gap, top: centerY },
      { side: 'right', left: pin.right + gap, top: centerY },
      { side: 'above', left: centerX, top: pin.top - height - gap },
      { side: 'below', left: centerX, top: pin.bottom + gap },
    ];
    let bestScore = Infinity;
    let bestBox: Box | undefined;
    for (const { side, left, top } of candidates) {
      const box = { left, top, right: left + width, bottom: top + height };
      const clippedArea = width * height - overlap(box, viewport);
      const score = clippedArea * 2 + occupied.reduce((area, other) => area + overlap(box, other), 0);
      if (score >= bestScore) continue;
      bestScore = score;
      bestBox = box;
      icons.dataset.side = side;
    }
    if (bestBox) occupied.push(bestBox);
  }
}

async function openMap() {
  const current = ++attempt;
  clearTimeout(loadTimeout);
  map?.remove();
  map = undefined;
  loading.value = !!container.value;
  failed.value = false;
  if (!container.value) return;
  const fail = () => {
    if (current !== attempt) return;
    loading.value = false;
    failed.value = true;
  };
  loadTimeout = setTimeout(fail, 25_000);
  try {
    const { sdk, createMapStyle, mapBounds } = await import('../services/map');
    const style = await createMapStyle();
    if (current !== attempt || !container.value || failed.value) return;
    const center: [number, number] = [props.station.longitude, props.station.latitude];
    const activeMap = new sdk.Map({ container: container.value, style, center, zoom: 17.5,
      minZoom: 15, maxZoom: 20, maxBounds: mapBounds, dragRotate: false, touchPitch: false });
    map = activeMap;
    activeMap.touchZoomRotate.disableRotation();
    activeMap.addControl(new sdk.NavigationControl({ showCompass: false }), 'top-left');
    const bounds = new sdk.LngLatBounds(center, center);
    const markers: { pin: HTMLElement; icons: HTMLElement }[] = [];
    for (const entrance of mappedEntrances.value) {
      if (entrance.longitude === null || entrance.latitude === null) continue;
      const location: [number, number] = [entrance.longitude, entrance.latitude];
      const pin = document.createElement('button');
      pin.type = 'button';
      pin.addEventListener('click', () => {
        if (props.selectable) emit('select', entrance.code);
        else selectedEntranceCode.value = entrance.code;
      });
      pin.className = 'entrance-pin';
      pin.textContent = displayCode(entrance.code);
      pin.setAttribute('aria-label', `ورودی ${displayCode(entrance.code)}`);
      const icons = markerIcons(entrance);
      pin.append(icons);
      new sdk.Marker({ element: pin }).setLngLat(location).addTo(activeMap);
      markers.push({ pin, icons });
      bounds.extend(location);
    }
    const updateIconPositions = () => positionIcons(activeMap.getContainer().getBoundingClientRect(), markers);
    activeMap.on('moveend', updateIconPositions);
    activeMap.on('resize', updateIconPositions);
    activeMap.fitBounds(bounds, { padding: 40, maxZoom: 17.5, duration: 0 });
    updateIconPositions();
    activeMap.once('load', () => {
      clearTimeout(loadTimeout);
      loading.value = false;
      failed.value = false;
    });
  } catch { clearTimeout(loadTimeout); fail(); }
}

onMounted(openMap);
watch(() => props.station.entrances, openMap, { flush: 'post' });
onBeforeUnmount(() => { attempt++; clearTimeout(loadTimeout); map?.remove(); });
</script>

<template>
  <section class="card station-entrances" aria-labelledby="station-entrances-title">
    <h2 id="station-entrances-title">ورودی‌ها</h2>
    <div v-if="mappedEntrances.length" ref="container" class="entrances-map" :aria-busy="loading"></div>
    <div v-if="selectedEntrance && !selectable" class="entrance-heading">
      <strong>ورودی {{ displayCode(selectedEntrance.code) }}</strong>
    </div>
    <p v-if="loading" role="status">در حال بارگذاری نقشه…</p>
    <p v-else-if="failed" role="status">نقشه بارگذاری نشد. <button class="text-button" type="button" @click="openMap">تلاش دوباره</button></p>
    <p v-if="!station.entrances.length">اطلاعات ورودی‌های این ایستگاه هنوز ثبت نشده است.</p>
    <ul v-if="unlocatedEntrances.length || failed" class="entrance-list">
      <li v-for="entrance in (failed ? station.entrances : unlocatedEntrances)" :key="entrance.code">
        <strong>ورودی {{ displayCode(entrance.code) }}</strong>
        <div class="entrance-icons">
          <img v-for="option in availableAccess(entrance)" :key="option.key" :src="option.icon" :alt="option.label">
        </div>
      </li>
    </ul>
    <RouterLink v-if="canContribute && !station.entrances.length" class="button contribute-link"
      :to="{ name: 'station-contribution-entrance', params: { stationId: station.id } }">ثبت اطلاعات</RouterLink>
  </section>
</template>

<style scoped>
.entrance-heading { margin-block: 4px 8px; }
.station-entrances { margin-block-start: 22px; }
.contribute-link { display: flex; width: fit-content; margin: 12px auto 0; }
.entrances-map { min-width: 0; height: clamp(260px, 52vh, 500px); border: 1px solid var(--border); border-radius: 16px; overflow: hidden; }
.entrances-map :deep(.entrance-pin) { display: grid; place-items: center; min-width: 28px; min-height: 28px; padding: 2px 5px; border: 2px solid white; border-radius: 50%; background: #7650a2; color: white; font-size: 16px; font-weight: 700; }
.entrance-icons, .entrances-map :deep(.entrance-icons) { display: flex; gap: 2px; }
.entrance-icons img, .entrances-map :deep(.entrance-icons img) { flex: none; width: 18px; height: 18px; }
.entrances-map :deep(.entrance-icons) { position: absolute; width: max-content; right: calc(100% + 2px); top: 50%; transform: translateY(-50%); padding: 2px; background: var(--surface); border-radius: 4px; pointer-events: none; }
.entrances-map :deep(.entrance-icons[data-side="right"]) { right: auto; left: calc(100% + 2px); }
.entrances-map :deep(.entrance-icons:is([data-side="above"], [data-side="below"])) { right: auto; left: 50%; transform: translateX(-50%); }
.entrances-map :deep(.entrance-icons[data-side="above"]) { top: auto; bottom: calc(100% + 2px); }
.entrances-map :deep(.entrance-icons[data-side="below"]) { top: calc(100% + 2px); }
.entrance-icons:empty, .entrances-map :deep(.entrance-icons:empty) { display: none; }
.entrance-list { display: grid; gap: 10px; list-style: none; padding: 0; }
</style>
