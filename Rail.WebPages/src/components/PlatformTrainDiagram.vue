<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, reactive, ref, shallowRef, watch } from 'vue';
import { authenticatedFetch } from '../services/auth';
import BoardingPositionForm from './BoardingPositionForm.vue';
import StationNameBadge from './StationNameBadge.vue';
import { platformAccessIcons as badges, type PlatformContribution } from '../services/stationContributions';

const props = defineProps<{ stationId: string; platform: PlatformContribution; transferPlatforms: PlatformContribution[]; confirmedPositions?: DoorAccess[]; reviewPositions?: DoorAccess[]; detailsLeft?: boolean; hideTerminals?: boolean }>();
const emit = defineEmits<{ review: [mainId: number] }>();
const readOnly = computed(() => !!(props.confirmedPositions ?? props.reviewPositions));
const choosingDoor = ref(false);
const selectedDoor = shallowRef<{ carriageNumber: number; doorNumber: number }>();
const addButton = ref<HTMLButtonElement>();
const doorInstructions = ref<HTMLElement>();
const positionForm = ref<InstanceType<typeof BoardingPositionForm>>();
const number = new Intl.NumberFormat('fa-IR', { useGrouping: false });
const gap = 10;
const cabLength = 36;
const baseDiagramWidth = 184;
const compactDiagramWidth = 140;
const trainLane = ref<HTMLElement>();
const laneWidth = ref(0);
const labelHeights = reactive(new Map<string, number>());
type DoorAccess = Record<typeof badges[number]['key'], boolean> & {
  carriageNumber: number; doorNumber: number; targetId: number | null; destinationName: string | null; confirmed: boolean; hasDestination: boolean;
  mainId: number | null; isOwner: boolean; canEdit: boolean; acceptCount: number; rejectCount: number; myVote: boolean | null;
  targetLineColor?: string | null;
};
const records = shallowRef<DoorAccess[]>();
const reviewingDoor = shallowRef<{ carriageNumber: number; doorNumber: number }>();
const highlightedMainId = ref<number | null>(null);
const reviewEntries = computed(() => reviewingDoor.value ? byDoor.value.get(`${reviewingDoor.value.carriageNumber}/${reviewingDoor.value.doorNumber}`) ?? [] : []);
const editableEntries = computed(() => selectedDoor.value ? (byDoor.value.get(`${selectedDoor.value.carriageNumber}/${selectedDoor.value.doorNumber}`) ?? []).filter(record => record.canEdit) : []);
const voteBusy = ref(false);
const voteError = ref('');
async function vote(record: DoorAccess, accept: boolean) {
  if (voteBusy.value || record.mainId === null) return;
  voteBusy.value = true;
  voteError.value = '';
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/platform/${props.platform.id}/positions/${record.mainId}/vote`, {
      method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ accept }),
    });
    if (!response.ok) throw new Error('Vote failed');
    await loadPositions();
  } catch { voteError.value = 'ثبت رأی انجام نشد. دوباره تلاش کنید.'; }
  finally { voteBusy.value = false; }
}
async function reviewDoor(key: string, mainId: number | null) {
  const [carriageNumber, doorNumber] = key.split('/').map(Number);
  selectedDoor.value = undefined;
  choosingDoor.value = false;
  highlightedMainId.value = mainId;
  reviewingDoor.value = { carriageNumber: carriageNumber!, doorNumber: doorNumber! };
  await nextTick();
  if (mainId !== null) {
    const entry = document.getElementById(`position-review-${mainId}`);
    entry?.scrollIntoView({ block: 'center' });
    entry?.focus({ preventScroll: true });
  }
}
function openEditor() {
  selectedDoor.value = reviewingDoor.value;
  reviewingDoor.value = undefined;
}
const failed = ref(false);
let request: AbortController | undefined;
async function loadPositions() {
  const provided = props.confirmedPositions ?? props.reviewPositions;
  if (provided) { records.value = provided; return; }
  request?.abort();
  const current = new AbortController();
  request = current;
  failed.value = false;
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/platform/${props.platform.id}/positions`, {
      signal: AbortSignal.any([current.signal, AbortSignal.timeout(15_000)]),
    });
    if (!response.ok) throw new Error('Unable to load boarding positions.');
    const result: DoorAccess[] = await response.json();
    if (!current.signal.aborted) records.value = result;
  } catch {
    if (!current.signal.aborted) failed.value = true;
  }
}
onMounted(loadPositions);
watch(() => props.reviewPositions, positions => { if (positions) records.value = positions; });
onBeforeUnmount(() => request?.abort());

const byDoor = computed(() => {
  const result = new Map<string, DoorAccess[]>();
  for (const record of records.value ?? []) {
    const key = `${record.carriageNumber}/${record.doorNumber}`;
    const entries = result.get(key) ?? [];
    entries.push(record);
    result.set(key, entries);
  }
  return result;
});
function isConfirmed(carriage: number, door: number) {
  return byDoor.value.get(`${carriage}/${door}`)?.some(record => record.confirmed) ?? false;
}
function destinationName(record: DoorAccess) {
  if (record.hasDestination === false) return 'موقعیت تأییدشده';
  if (record.targetId === null) return 'خروج از ایستگاه';
  return props.transferPlatforms.find(platform => platform.id === record.targetId)?.directionNameFa ?? record.destinationName ?? 'مسیر دیگر';
}
function destinationColor(record: DoorAccess) {
  const color = record.targetLineColor ?? props.transferPlatforms.find(platform => platform.id === record.targetId)?.lineColor;
  return color && /^#[\da-f]{6}$/i.test(color) ? color : lineColor.value;
}
const carriageNumberX = computed(() => props.confirmedPositions ? 44 : 28);
function carriageNumberY(carriage: { height: number; front: boolean }) {
  const cabOffset = props.confirmedPositions && carriage.front ? cabLength / 2 * (frontAtBottom.value ? -1 : 1) : 0;
  return carriage.height / 2 + cabOffset;
}
const doors = computed(() => props.platform.doorsPerCarriage ?? 0);
const carriageHeight = computed(() => props.confirmedPositions ? Math.max(84, (doors.value * 12 + 20) * 1.5) : Math.max(108, doors.value * 23 + 20));
const recordHeight = computed(() => props.confirmedPositions ? 94 : 26);
// Give extra width to the labels while keeping the train at the same scale on wider screens.
const diagramWidth = computed(() => props.confirmedPositions
  ? baseDiagramWidth * Math.max(1, laneWidth.value / compactDiagramWidth) : baseDiagramWidth);
const labelWidth = computed(() => props.confirmedPositions ? diagramWidth.value - 63 : 117);
const trainHeight = computed(() => {
  const last = carriages.value.at(-1);
  return Math.max(last ? last.top + last.height : 0, positionLabels.value.at(-1)?.bottom ?? 0);
});
const frontAtBottom = computed(() => props.platform.towardHigherSequence);
const doorNumbers = computed(() => Array.from({ length: doors.value }, (_, index) => frontAtBottom.value ? doors.value - index : index + 1));
const carriages = computed(() => {
  let top = props.confirmedPositions && !frontAtBottom.value ? -cabLength : 0;
  const slotHeight = (carriageHeight.value - 20) / Math.max(1, doors.value);
  return Array.from({ length: props.platform.carriageCount }, (_, index) => {
  const carriageNumber = frontAtBottom.value ? props.platform.carriageCount - index : index + 1;
  const front = carriageNumber === 1;
  const firstSlotTop = 10 + (front && !frontAtBottom.value ? cabLength : 0);
  const slots = doorNumbers.value.map((door, doorIndex) => {
    const candidates = byDoor.value.get(`${carriageNumber}/${door}`) ?? [];
    const entries = candidates.filter(record => props.reviewPositions || record.confirmed || !candidates.some(other => other.targetId === record.targetId
      && (other.acceptCount > record.acceptCount || (other.acceptCount === record.acceptCount
        && (other.rejectCount < record.rejectCount || (other.rejectCount === record.rejectCount
          && (other.mainId ?? Infinity) < (record.mainId ?? Infinity)))))));
    const y = firstSlotTop + (doorIndex + 0.5) * slotHeight - 7;
    return { door, entries, y };
  });
  const carriage = {
    number: carriageNumber,
    front,
    top,
    height: carriageHeight.value + (front ? cabLength : 0),
    slots,
  };
  top += carriage.height + gap;
  return carriage;
  });
});
const positionLabels = computed(() => {
  let nextTop = 0;
  return carriages.value.flatMap(carriage => carriage.slots.filter(slot => slot.entries.length).map(slot => {
    const key = `${carriage.number}/${slot.door}`;
    const doorY = carriage.top + slot.y + 7;
    const estimatedHeight = slot.entries.length * (recordHeight.value + 2) - 2;
    const height = labelHeights.get(key) ?? estimatedHeight;
    const anchorOffset = Math.min(height, recordHeight.value) / 2;
    const top = Math.max(nextTop, doorY - anchorOffset);
    const bottom = top + height;
    nextTop = bottom + 2;
    return { key, entries: slot.entries, doorY, height, top, bottom, anchorY: top + anchorOffset };
  }));
});
watch([trainLane, carriages], ([lane], _, onCleanup) => {
  if (!props.confirmedPositions || !lane) return;
  const observer = new ResizeObserver(entries => {
    for (const { target, contentRect } of entries) {
      if (target === lane) {
        laneWidth.value = contentRect.width;
      } else {
        const key = (target as HTMLElement).dataset.labelKey;
        if (key) labelHeights.set(key, Math.ceil(contentRect.height));
      }
    }
  });
  observer.observe(lane);
  for (const label of lane.querySelectorAll('.door-records')) observer.observe(label);
  onCleanup(() => observer.disconnect());
}, { flush: 'post' });

function connector(doorY: number, anchorY: number) {
  if (props.detailsLeft) {
    const right = diagramWidth.value;
    return `M${right - 52} ${doorY}H${right - 56}L${right - 60} ${anchorY}H${right - 62}`;
  }
  return props.confirmedPositions ? `M52 ${doorY}H56L60 ${anchorY}H62` : `M59 ${doorY}H62L65 ${anchorY}H66`;
}
const firstTerminal = computed(() => frontAtBottom.value ? props.platform.originNameFa : props.platform.directionNameFa);
const lastTerminal = computed(() => frontAtBottom.value ? props.platform.directionNameFa : props.platform.originNameFa);
const lineColors = computed(() => ({ [props.platform.lineId]: props.platform.lineColor }));
const lineColor = computed(() => /^#[\da-f]{6}$/i.test(props.platform.lineColor) ? props.platform.lineColor : 'var(--teal)');
const trainLabel = computed(() => `قطار ${number.format(props.platform.carriageCount)} واگن، به سمت ${props.platform.directionNameFa}`
  + (doors.value ? `، هر واگن ${number.format(doors.value)} در` : ''));

async function startDoorSelection() {
  choosingDoor.value = true;
  await nextTick();
  doorInstructions.value?.focus();
}

async function selectDoor(carriageNumber: number, doorNumber: number) {
  if (readOnly.value || !records.value || failed.value || isConfirmed(carriageNumber, doorNumber)) return;
  if (byDoor.value.get(`${carriageNumber}/${doorNumber}`)?.length) {
    selectedDoor.value = undefined;
    highlightedMainId.value = null;
    reviewingDoor.value = { carriageNumber, doorNumber };
    choosingDoor.value = false;
    return;
  }
  selectedDoor.value = { carriageNumber, doorNumber };
  choosingDoor.value = false;
  await nextTick();
  positionForm.value?.focusHeading();
}

function selectReviewRecord(key: string, record: DoorAccess) {
  if (record.confirmed) return;
  if (props.reviewPositions && record.mainId !== null) emit('review', record.mainId);
  else if (!readOnly.value) void reviewDoor(key, record.mainId);
}

async function closePosition() {
  selectedDoor.value = undefined;
  choosingDoor.value = false;
  await nextTick();
  addButton.value?.focus();
}

async function cancelDoorSelection() {
  if (!selectedDoor.value) { await closePosition(); return; }
  choosingDoor.value = false;
  await nextTick();
  positionForm.value?.focusHeading();
}
</script>

<template>
  <section v-if="reviewingDoor" class="card position-review">
    <button class="review-close" type="button" aria-label="بستن" @click="reviewingDoor = undefined">×</button>
    <h2>اطلاعات ثبت‌شده برای این در</h2>
    <div v-for="record in reviewEntries" :id="record.mainId === null ? undefined : `position-review-${record.mainId}`" :key="record.mainId ?? record.targetId ?? 'exit'" class="review-record"
      :class="{ 'highlighted-review': record.mainId !== null && record.mainId === highlightedMainId }" tabindex="-1"
      :aria-current="record.mainId !== null && record.mainId === highlightedMainId ? 'true' : undefined">
      <div class="review-title-row">
      <strong>{{ destinationName(record) }}</strong>
      <div v-if="!record.confirmed" class="review-votes" :class="{ 'own-entry-votes': record.isOwner }">
        <button v-if="record.isOwner || record.myVote !== true" type="button" class="review-vote accept-vote" aria-label="تأیید" :disabled="record.isOwner || voteBusy" @click="vote(record, true)">✓</button>
        <button v-if="record.isOwner || record.myVote !== false" type="button" class="review-vote reject-vote" aria-label="رد" :disabled="record.isOwner || voteBusy" @click="vote(record, false)">×</button>
      </div>
      </div>
      <span class="door-badges"><template v-for="badge in badges" :key="badge.key"><img v-if="record[badge.key]" :src="badge.icon" :alt="badge.label"></template></span>
    </div>
    <p v-if="voteError" role="alert">{{ voteError }}</p>
    <button class="button" type="button" @click="openEditor">{{ reviewEntries.some(record => record.canEdit) ? 'ویرایش اطلاعات من' : 'ثبت اطلاعات دیگر' }}</button>
  </section>
  <BoardingPositionForm v-if="selectedDoor" v-show="!choosingDoor" :key="`${selectedDoor.carriageNumber}/${selectedDoor.doorNumber}`" ref="positionForm" :station-id="stationId"
    :platform="platform" :transfer-platforms="transferPlatforms" :carriage-number="selectedDoor.carriageNumber"
    :door-number="selectedDoor.doorNumber" :initial-entries="editableEntries" @close="closePosition" @saved="loadPositions" />
  <div v-if="choosingDoor" class="door-prompt">
    <p ref="doorInstructions" tabindex="-1">در موردنظر را روی قطار انتخاب کنید.</p>
    <button class="text-button" type="button" @click="cancelDoorSelection">انصراف</button>
  </div>
  <button v-else-if="!readOnly && !selectedDoor && !reviewingDoor" ref="addButton" class="button position-button" type="button"
    :disabled="!doors || !records || failed || carriages.every(carriage => carriage.slots.every(slot => isConfirmed(carriage.number, slot.door)))"
    @click="startDoorSelection">افزودن موقعیت جدید</button>
  <p v-if="failed" role="status">اطلاعات موقعیت‌ها دریافت نشد. <button class="text-button" type="button" @click="loadPositions">تلاش دوباره</button></p>
  <div class="platform-layout">
    <figure ref="trainLane" class="train-lane" :class="{ 'details-left': detailsLeft, compact: !!confirmedPositions }" :style="{ '--line-color': lineColor }">
      <StationNameBadge v-if="!hideTerminals" :name="firstTerminal" :line-id="platform.lineId" :line-colors="lineColors" />
      <span v-if="!hideTerminals" class="continuation" aria-hidden="true"><i></i><i></i><i></i></span>
      <svg class="platform-train" role="group" :aria-label="trainLabel" :viewBox="`0 0 ${diagramWidth} ${trainHeight}`">
        <g v-for="(carriage, index) in carriages" :key="carriage.number" class="carriage"
          :transform="confirmedPositions ? (detailsLeft ? `translate(${diagramWidth - 3.4} ${carriage.top}) scale(-.55 1)` : `translate(3.4 ${carriage.top}) scale(.55 1)`) : `translate(0 ${carriage.top}) scale(.67 1)`">
          <path v-if="index < carriages.length - 1" class="coupling" :d="`M52 ${carriage.height - 2}v${gap + 4}`" />
          <g v-if="carriage.front" class="cab" :transform="frontAtBottom ? `translate(0 ${carriage.height}) scale(1 -1)` : undefined">
            <path class="carriage-body" :d="`M16 40Q16 28 28 22L67 3Q86 -3 88 15V${carriage.height - 8}
              Q88 ${carriage.height - 2} 82 ${carriage.height - 2}H22Q16 ${carriage.height - 2} 16 ${carriage.height - 8}Z`" />
            <path class="windshield" d="M32 24L65 8V23Q65 33 55 33H32Z" />
          </g>
          <rect v-else class="carriage-body" x="16" y="2" width="72" :height="carriage.height - 4" rx="6" />
          <text class="carriage-number" :x="carriageNumberX" :y="carriageNumberY(carriage)" :transform="confirmedPositions ? `translate(${carriageNumberX} ${carriageNumberY(carriage)}) scale(${detailsLeft ? -1.818 : 1.818} 1) rotate(${frontAtBottom ? 90 : -90}) translate(${-carriageNumberX} ${-carriageNumberY(carriage)})` : `translate(${carriageNumberX} 0) scale(1.49 1) translate(${-carriageNumberX} 0)`" dominant-baseline="central" text-anchor="middle">
            {{ number.format(carriage.number) }}
          </text>
          <g v-for="{ door, y } in carriage.slots" :key="door" class="door-control"
            :class="{ 'door-available': choosingDoor && !isConfirmed(carriage.number, door), 'door-clickable': !readOnly && !!records && !failed && !isConfirmed(carriage.number, door), 'door-selected': selectedDoor?.carriageNumber === carriage.number && selectedDoor.doorNumber === door }"
            :transform="`translate(0 ${y})`"
            :role="!readOnly ? 'button' : undefined" :tabindex="!readOnly && records && !failed && !isConfirmed(carriage.number, door) ? 0 : undefined"
            :aria-disabled="!readOnly && (!records || failed || isConfirmed(carriage.number, door)) ? true : undefined"
            :aria-label="!readOnly ? `واگن ${number.format(carriage.number)}، در ${number.format(door)}` : undefined"
            :aria-pressed="choosingDoor ? selectedDoor?.carriageNumber === carriage.number && selectedDoor.doorNumber === door : undefined"
            @click="selectDoor(carriage.number, door)" @keydown.enter.prevent="selectDoor(carriage.number, door)"
            @keydown.space.prevent="selectDoor(carriage.number, door)">
            <rect class="train-door" x="42" :y="confirmedPositions ? 5 : 0" width="37" :height="confirmedPositions ? 4 : 14" :rx="confirmedPositions ? 1 : 3" />
            <text v-if="choosingDoor || (selectedDoor?.carriageNumber === carriage.number && selectedDoor.doorNumber === door)"
              class="door-number" x="60.5" y="7" :transform="confirmedPositions ? undefined : 'translate(60.5 0) scale(1.49 1) translate(-60.5 0)'" dominant-baseline="central" text-anchor="middle" aria-hidden="true">{{ number.format(door) }}</text>
          </g>
        </g>
        <g v-for="{ key, entries, doorY, top, height, anchorY } in positionLabels" :key="key">
            <path class="door-connector" :d="connector(doorY, anchorY)" :style="{ stroke: destinationColor(entries[0]!) }" />
            <foreignObject :x="detailsLeft ? 1 : confirmedPositions ? 62 : 66" :y="top" :width="labelWidth" :height="height">
              <div xmlns="http://www.w3.org/1999/xhtml" class="door-records" :data-label-key="key" dir="rtl">
                <div v-for="record in entries" :key="record.mainId ?? record.targetId ?? 'exit'" class="door-record" :class="{ pending: !record.confirmed }" :style="{ borderColor: destinationColor(record) }"
                  :role="!record.confirmed ? 'button' : undefined" :tabindex="!record.confirmed ? 0 : undefined"
                  @click="selectReviewRecord(key, record)" @keydown.enter.prevent="selectReviewRecord(key, record)"
                  @keydown.space.prevent="selectReviewRecord(key, record)">
                  <strong :title="destinationName(record)">{{ destinationName(record) }}</strong>
                  <span class="door-badges">
                    <template v-for="badge in badges" :key="badge.key">
                      <img v-if="record[badge.key]" :src="badge.icon" :alt="badge.label" :title="badge.label">
                    </template>
                  </span>
                </div>
              </div>
            </foreignObject>
        </g>
      </svg>
      <span v-if="!hideTerminals" class="continuation" aria-hidden="true"><i></i><i></i><i></i></span>
      <StationNameBadge v-if="!hideTerminals" :name="lastTerminal" :line-id="platform.lineId" :line-colors="lineColors" />
      <figcaption v-if="!doors">تعداد درهای هر واگن ثبت نشده است.</figcaption>
    </figure>
  </div>
</template>

<style scoped>
.position-button:disabled { cursor: default; }
.door-prompt { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 16px; }
.door-prompt p { color: var(--ink); }
.platform-layout { max-width: 360px; direction: ltr; margin-block-start: 24px; }
.train-lane { display: grid; grid-template-columns: 37.87% 1fr; min-width: 0; justify-items: center; gap: 7px 0; direction: ltr; margin: 0; }
.train-lane.details-left { grid-template-columns: 1fr 56.5%; }
.train-lane.compact { grid-template-columns: 34.78% 1fr; }
.train-lane.compact.details-left { grid-template-columns: 1fr 34.78%; }
.train-lane.details-left :deep(.station-name-badge), .details-left .continuation, .details-left figcaption { grid-column: 2; }
.train-lane :deep(.station-name-badge) {
  grid-column: 1;
  justify-self: center;
  padding: 3px 8px;
  font-size: clamp(15px, 4vw, 19px);
  line-height: 1.35;
  text-align: center;
}
.continuation { grid-column: 1; display: grid; justify-items: center; gap: 4px; }
.continuation i { width: 3px; height: 3px; border-radius: 50%; background: var(--line-color); }
.platform-train { display: block; grid-column: 1 / -1; width: 100%; height: auto; }
.compact .platform-train { overflow: visible; }
.door-connector { fill: none; stroke: var(--line-color); stroke-width: 1.4; }
.compact .door-connector { stroke-width: 4; stroke-linecap: round; stroke-linejoin: round; }
.door-records { display: grid; gap: 2px; }
.door-record { box-sizing: border-box; height: 26px; border: 1px solid var(--line-color); border-radius: 4px; background: var(--surface); padding: 2px 3px; font-size: 8px; line-height: 10px; }
.door-record strong { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.door-record.pending { border-style: dashed; cursor: pointer; }
.review-record { padding-block: 12px; border-bottom: 1px solid var(--border); }
.review-record.highlighted-review { padding: 10px; border: 2px solid var(--teal); border-radius: 12px; background: var(--active); }
.review-record .door-badges img { width: 24px; height: 24px; }
.position-review { position: relative; }
.position-review h2 { padding-inline-end: 32px; }
.review-close { position: absolute; inset-block-start: 12px; inset-inline-end: 12px; display: grid; place-items: center; width: 32px; height: 32px; padding: 0; border: 0; border-radius: 8px; background: transparent; color: var(--ink); font-size: 26px; cursor: pointer; }
.review-title-row { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-block-end: 6px; }
.review-votes { display: flex; flex: none; direction: rtl; gap: 8px; }
.review-vote { display: grid; place-items: center; width: 36px; height: 36px; padding: 0; border: 2px solid transparent; border-radius: 10px; color: #fff; font-size: 24px; cursor: pointer; }
.accept-vote { background: #188448; }
.reject-vote { background: #bd343b; }
.review-vote[aria-pressed="true"] { border-color: var(--ink); }
.review-vote:disabled { opacity: .6; cursor: wait; }
.own-entry-votes .review-vote:disabled { background: #666f73; color: #d3d7d9; opacity: 1; cursor: default; }
.door-badges { display: flex; gap: 2px; }
.door-badges img { width: 10px; height: 10px; }
.compact .door-records { grid-template-columns: minmax(0, 1fr); }
.compact .door-record { display: flex; flex-direction: column; gap: 5px; height: auto; padding: 4px; border-width: 4px; border-radius:10px;  font-size: 20px; line-height: 26px; }
.compact .door-record strong { text-align: right; white-space: normal; overflow-wrap: anywhere; }
.compact .door-badges { direction: ltr; flex-wrap: wrap; gap: 3px; justify-content: flex-start; }
.compact .door-badges:empty { display: none; }
.compact .door-badges img { width: 26px; height: 26px; }
.coupling { stroke: var(--muted); stroke-width: 4; }
.carriage-body { fill: var(--surface); stroke: var(--line-color); stroke-width: 2.5; }
.windshield, .train-door { fill: var(--ink); }
text { fill: var(--ink); font-size: 13px; font-weight: 650; }
.train-lane:not(.compact) .carriage-number, .train-lane:not(.compact) .door-number { fill: white; font-weight: 500; paint-order: stroke; stroke: #000; stroke-width: 1.5px; stroke-linejoin: round; }
.compact .carriage-number { font-size: 24px; font-weight: 800; paint-order: stroke; stroke: #000; stroke-width: 5px; stroke-linejoin: round; }
.door-control:focus-visible { outline: none; }
.door-control:focus-visible .train-door { stroke: var(--ink); stroke-width: 1.8px; }
.door-clickable { cursor: pointer; }
.door-available .train-door { fill: var(--teal); }
.door-available .door-number { fill: var(--canvas); }
.door-number { fill: var(--canvas); }
.door-control .door-number { font-size: 10px; pointer-events: none; }
.door-selected .train-door { fill: #f4ce50; }
.door-selected .door-number { fill: #242b30; }
figcaption { grid-column: 1; color: var(--muted); text-align: center; font-size: 12px; }
</style>
