<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import escalatorIn from '../assets/escalator-in.svg';
import escalatorOut from '../assets/escalator-out.svg';
import stairs from '../assets/stairs.svg';
import elevator from '../assets/elevator.svg';
import { AuthError, authenticatedFetch } from '../services/auth';
import { isStationClosedForContributions } from '../services/stationContributions';
import type { PlatformContribution } from '../services/stationContributions';

const props = defineProps<{ stationId: string; platform: PlatformContribution; transferPlatforms: PlatformContribution[];
  carriageNumber: number; doorNumber: number; initialEntries?: (AccessFlags & { targetId: number | null })[] }>();
const emit = defineEmits<{ close: []; changeDoor: []; saved: [] }>();

const accessOptions = [
  { key: 'escalatorIn', label: 'پله برقی به این سکو', icon: escalatorIn },
  { key: 'escalatorOut', label: 'پله برقی از این سکو', icon: escalatorOut },
  { key: 'stairs', label: 'پله', icon: stairs },
  { key: 'elevator', label: 'آسانسور', icon: elevator },
] as const;
type AccessFlags = Record<typeof accessOptions[number]['key'], boolean>;
interface Destination { id: number | null; label: string; color?: string }
const exit: Destination = { id: null, label: 'خروج از ایستگاه' };
const choices = computed<Destination[]>(() => [exit, ...props.transferPlatforms.map(platform => ({
  id: platform.id, label: `${platform.lineNameFa} · به سمت ${platform.directionNameFa}`,
  color: /^#[\da-f]{6}$/i.test(platform.lineColor) ? platform.lineColor : undefined,
}))]);

const route = useRoute();
const router = useRouter();
const number = new Intl.NumberFormat('fa-IR', { useGrouping: false });
const destinationHeading = ref<HTMLElement>();
const saved = ref(false);
const byDestination = reactive(new Map<number | null, AccessFlags>());
const selected = computed(() => choices.value.flatMap(choice => {
  const access = byDestination.get(choice.id);
  return access ? [{ choice, access }] : [];
}));
const saving = ref(false);
const error = ref('');
let request: AbortController | undefined;

function selectDestination(id: number | null, checked: boolean) {
  if (checked && !byDestination.has(id)) byDestination.set(id, { escalatorIn: false, escalatorOut: false, stairs: false, elevator: false });
  if (!checked) byDestination.delete(id);
  error.value = '';
}

function changeDoor() {
  error.value = '';
  emit('changeDoor');
}

async function save() {
  if (saving.value) return;
  if (!selected.value.length) { error.value = 'حداقل یک مقصد را انتخاب کنید.'; return; }
  if (selected.value.some(({ access }) => !Object.values(access).some(Boolean))) {
    error.value = 'برای هر مقصد، حداقل یک راه دسترسی انتخاب کنید.';
    return;
  }

  const savingRequest = new AbortController();
  request = savingRequest;
  saving.value = true;
  error.value = '';
  try {
    const response = await authenticatedFetch(`/api/stations/${encodeURIComponent(props.stationId)}/contributions/platform/${props.platform.id}/positions`, {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ carriageNumber: props.carriageNumber, doorNumber: props.doorNumber,
        destinations: selected.value.map(({ choice, access }) => ({ toTrainConfigurationId: choice.id, ...access })) }),
      signal: AbortSignal.any([savingRequest.signal, AbortSignal.timeout(15_000)]),
    });
    if (savingRequest.signal.aborted) return;
    if (response.status === 401) throw new AuthError(401);
    if (response.ok) { saved.value = true; emit('saved'); }
    else if (response.status === 409) {
      const problem = await response.json().catch(() => undefined);
      error.value = problem?.code === 'boarding_door_confirmed'
        ? 'این در اطلاعات تأییدشده دارد. در دیگری را انتخاب کنید.'
        : problem?.code === 'boarding_data_exists'
        ? 'این اطلاعات قبلاً ثبت شده است. می‌توانید اطلاعات موجود را تأیید کنید یا اطلاعات جدیدی وارد کنید.'
        : 'برای یکی از مقصدهای این در، اطلاعات متفاوتی ثبت شده است.';
    }
    else if (response.status === 400) error.value = 'واگن، در یا مقصدهای انتخاب‌شده را بررسی کنید.';
    else if (await isStationClosedForContributions(response)) error.value = 'در حال حاضر برای این ایستگاه اطلاعات جدید دریافت نمی‌شود.';
    else throw new Error('Boarding position submission failed.');
  } catch (cause) {
    if (savingRequest.signal.aborted) return;
    if (cause instanceof AuthError && cause.status === 401) {
      await router.replace({ name: 'login', query: { returnTo: route.fullPath } });
      return;
    }
    error.value = 'ثبت موقعیت انجام نشد. دوباره تلاش کنید.';
  } finally { saving.value = false; }
}

for (const entry of props.initialEntries ?? []) {
  byDestination.set(entry.targetId, { escalatorIn: entry.escalatorIn, escalatorOut: entry.escalatorOut, stairs: entry.stairs, elevator: entry.elevator });
}
if (!props.transferPlatforms.length && !byDestination.size) selectDestination(null, true);
defineExpose({ focusHeading: () => destinationHeading.value?.focus() });
onBeforeUnmount(() => request?.abort());
</script>

<template>
  <section class="card position-form" aria-label="افزودن موقعیت جدید">
    <button v-if="!saved" class="position-close" type="button" aria-label="انصراف" :disabled="saving" @click="emit('close')">×</button>
    <form v-if="!saved" @submit.prevent="save">
      <h2 ref="destinationHeading" tabindex="-1">واگن {{ number.format(carriageNumber) }}، در {{ number.format(doorNumber) }}</h2>
      <fieldset :disabled="saving">
        <fieldset class="destination-choices">
          <legend v-if="transferPlatforms.length">این در به کدام مقصدها راه دارد؟</legend>
          <div v-for="choice in choices" :key="choice.id ?? 'exit'" class="destination-group" :class="{ selected: byDestination.has(choice.id) }">
          <label v-if="transferPlatforms.length" class="destination-choice" :style="{ borderColor: choice.color }">
            <input type="checkbox" :checked="byDestination.has(choice.id)"
              @change="selectDestination(choice.id, ($event.target as HTMLInputElement).checked)">
            <span>{{ choice.label }}</span>
          </label>
        <fieldset v-if="byDestination.has(choice.id)" class="access-options">
          <legend>{{ transferPlatforms.length ? `راه‌های دسترسی به ${choice.label}` : 'راه‌های خروج از ایستگاه' }}</legend>
          <div class="badge-grid">
            <label v-for="badge in accessOptions" :key="badge.key" class="access-option" :class="{ checked: byDestination.get(choice.id)![badge.key] }">
              <input v-model="byDestination.get(choice.id)![badge.key]" type="checkbox" @change="error = ''">
              <img :src="badge.icon" width="40" height="40" alt="">
              <span>{{ badge.label }}</span>
            </label>
          </div>
        </fieldset>
          </div>
        </fieldset>

        <p v-if="error" class="form-error" role="alert">{{ error }}</p>
        <div class="form-actions">
          <button class="button" type="submit">{{ saving ? 'در حال ثبت…' : 'ثبت موقعیت' }}</button>
          <button class="text-button change-door" type="button" @click="changeDoor">تغییر واگن و در</button>
        </div>
      </fieldset>
    </form>

    <template v-else>
      <p role="status">اطلاعات موقعیت ثبت شد و در انتظار بررسی است.</p>
      <button class="button" type="button" @click="emit('close')">انجام شد</button>
    </template>
  </section>
</template>

<style scoped>
.position-form { position: relative; margin-block-start: 16px; }
.position-form h2 { padding-inline-end: 32px; }
.position-close { position: absolute; inset-block-start: 12px; inset-inline-end: 12px; display: grid; place-items: center; width: 32px; height: 32px; padding: 0; border: 0; border-radius: 8px; background: transparent; color: var(--ink); font-size: 26px; cursor: pointer; }
.position-form fieldset { min-width: 0; border: 0; padding: 0; margin: 0; }
.position-form legend { font-weight: 650; margin-block-end: 8px; padding: 0; }
.position-form :is(.destination-choices, .access-options) { margin-block-start: 16px; }
.destination-choices, .badge-grid { display: grid; gap: 8px; }
.destination-group.selected:not(:last-child) { margin-block-end: 42px; }
.badge-grid { grid-template-columns: repeat(auto-fit, minmax(min(100%, 108px), 1fr)); }
.destination-choice, .access-option { display: flex; align-items: center; gap: 8px; padding: 8px 10px;
  min-height: 46px; border: 1px solid var(--border); border-radius: 12px; cursor: pointer; }
.access-option { position: relative; flex-direction: column; justify-content: center; text-align: center; font-size: 13px; }
.access-option input { position: absolute; inset-block-start: 8px; inset-inline-start: 8px; }
.access-option.checked { border-color: var(--teal); background: var(--active); }
.access-option img { flex: none; }
.position-form input[type="checkbox"] { margin: 0; width: 16px; height: 16px; accent-color: var(--teal); }
.form-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 16px; margin-block-start: 12px; }
.form-actions .button { margin: 0; }
.form-actions .change-door { margin-inline-start: auto; }
.form-error { color: var(--ink); margin-block-start: 12px; border-inline-start: 3px solid #d14b4b; padding-inline-start: 10px; }
</style>
