<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import { bridge, useAuth } from '../services/auth';
import {
  featureAreas, feedbackError, feedbackFieldLabel, feedbackKinds, feedbackRequest, informationAreas, informationFields,
  informationHints, reportContext,
} from '../services/feedback';
import type { FeedbackKind } from '../services/feedback';
import { parseFeedbackTripLink } from '../services/feedbackTrip';

declare const __RAIL_PREVIEW_VERSION__: string;

const route = useRoute();
const router = useRouter();
const { ready, user, isAdmin } = useAuth();
const kind = ref<FeedbackKind | ''>('');
const area = ref('');
const description = ref('');
const email = ref('');
const fields = ref<Record<string, string>>({});
const busy = ref(false);
const error = ref('');
const receipt = ref<{ id: string; trackingCode?: string }>();
const copyMessage = ref('');
const receiptHeading = ref<HTMLElement>();
const receiptInput = ref<HTMLInputElement>();
const descriptionInput = ref<HTMLTextAreaElement>();
let submission: { id: string; guestCode: string } | undefined;
let request: AbortController | undefined;
let nativeClient = '';
const linkedContext = computed(() => reportContext(route.query));
const quickArea = computed(() => route.query.quick === '1' && route.query.kind === 'information' &&
  typeof route.query.area === 'string' && Object.hasOwn(informationAreas, route.query.area)
  ? route.query.area as keyof typeof informationAreas : undefined);
const tripReplay = computed(() => quickArea.value === 'trip'
  ? parseFeedbackTripLink(router.options.history.state.feedbackTripLink) : undefined);
const storageKey = computed(() => `rail.feedback.draft.v1.${user.value?.id ?? 'guest'}.${route.fullPath}${tripReplay.value ? '.' + tripReplay.value : ''}`);
const areas = computed(() => kind.value === 'information' ? informationAreas :
  Object.fromEntries(Object.entries(featureAreas).filter(([id]) => id !== 'admin' || isAdmin.value)));
const topic = computed(() => kind.value === 'information' && Object.hasOwn(informationFields, area.value)
  ? area.value as keyof typeof informationFields : undefined);
const visibleFields = computed(() => topic.value ? informationFields[topic.value] : []);
const descriptionLabel = computed(() => kind.value === 'suggestion' ? 'چه تغییری پیشنهاد می‌کنید؟'
  : kind.value === 'information' ? 'ریل چه چیزی نشان داد و اطلاعات درست چیست؟' : 'چه اتفاقی افتاد و انتظار داشتید چه شود؟');

watch([ready, storageKey], async ([initialized, key]) => {
  if (!initialized) return;
  request?.abort();
  busy.value = false;
  error.value = '';
  receipt.value = undefined;
  copyMessage.value = '';
  const initialKind = route.query.kind;
  kind.value = typeof initialKind === 'string' && Object.hasOwn(feedbackKinds, initialKind) ? initialKind as FeedbackKind : '';
  const initialArea = route.query.area;
  area.value = typeof initialArea === 'string' && Object.hasOwn(areas.value, initialArea) ? initialArea : '';
  description.value = '';
  email.value = '';
  fields.value = { ...linkedContext.value };
  submission = undefined;
  try {
    const saved = sessionStorage.getItem(key);
    if (saved) {
      const draft = JSON.parse(saved);
      if (!quickArea.value) {
        kind.value = draft.kind;
        area.value = draft.area;
      }
      description.value = draft.description;
      email.value = draft.email;
      fields.value = draft.fields;
      submission = draft.submission;
    }
  } catch { /* The form also works without browser storage. */ }
  if (quickArea.value) {
    await nextTick();
    descriptionInput.value?.focus({ preventScroll: true });
  }
}, { immediate: true });

function saveDraft() {
  try {
    sessionStorage.setItem(storageKey.value, JSON.stringify({
      kind: kind.value, area: area.value, description: description.value, email: email.value, fields: fields.value, submission,
    }));
  } catch { /* Keep the editable draft in memory. */ }
}
watch([kind, area, description, email, fields], () => {
  if (ready.value && !receipt.value) saveDraft();
}, { deep: true });

onMounted(() => {
  void bridge().then(native => native?.InvokeDotNet('ReadAppNoticeClient')).then(client => {
    if (typeof client === 'string') nativeClient = client;
  }).catch(() => { /* The report can still be submitted when the native bridge fails. */ });
});

async function submit() {
  if (busy.value || !ready.value || !kind.value) return;
  if (!description.value.trim()) { error.value = 'توضیح گزارش را بنویسید.'; return; }
  const controller = new AbortController();
  request = controller;
  busy.value = true;
  error.value = '';
  const guest = !user.value;
  try {
    submission ??= { id: crypto.randomUUID(), guestCode: crypto.randomUUID() };
    saveDraft();
    const context = quickArea.value ? { ...linkedContext.value } : reportContext({
      ...linkedContext.value,
      ...Object.fromEntries(visibleFields.value.map(key => [key, fields.value[key]?.trim()])),
    });
    const [platform, version] = nativeClient.split(':');
    if (platform || navigator.platform) context.platform = (platform || navigator.platform).slice(0, 400);
    if (version || __RAIL_PREVIEW_VERSION__) context.version = (version || __RAIL_PREVIEW_VERSION__).slice(0, 43);
    const tracking = submission;
    const stored = await feedbackRequest<{ id: string }>('/api/feedback', !guest,
      AbortSignal.any([controller.signal, AbortSignal.timeout(30_000)]), 'POST', {
        id: tracking.id, guestCode: guest ? tracking.guestCode : null, guestEmail: guest && email.value.trim() ? email.value.trim() : null,
        kind: kind.value, area: area.value || null, description: description.value.trim(),
        context: tripReplay.value
          ? { tripReplay: tripReplay.value, ...Object.fromEntries(Object.entries(context).slice(0, 17)) }
          : Object.fromEntries(Object.entries(context).slice(0, 18)),
      });
    if (controller.signal.aborted) return;
    receipt.value = { id: stored.id, trackingCode: guest ? `${stored.id}.${tracking.guestCode}` : undefined };
    try { sessionStorage.removeItem(storageKey.value); } catch { /* Storage is optional. */ }
    await nextTick();
    receiptHeading.value?.focus();
  } catch (reason) {
    if (!controller.signal.aborted) error.value = feedbackError(reason);
  } finally {
    if (request === controller) busy.value = false;
  }
}

async function copyCode() {
  if (!receipt.value?.trackingCode) return;
  try {
    await navigator.clipboard.writeText(receipt.value.trackingCode);
    copyMessage.value = 'کد پیگیری کپی شد.';
  } catch {
    receiptInput.value?.select();
    copyMessage.value = 'کد را از کادر بالا کپی کنید.';
  }
}
onBeforeUnmount(() => request?.abort());
</script>

<template>
  <PageHeading :title="quickArea ? 'گزارش اطلاعات نادرست' : 'گزارش مشکل و پیشنهاد'" />
  <section class="card feedback-form" dir="rtl">
    <div v-if="receipt" class="feedback-fields">
      <h2 ref="receiptHeading" tabindex="-1">گزارش ثبت شد</h2>
      <template v-if="receipt.trackingCode">
        <p>کد پیگیری را نگه دارید. برای دیدن پاسخ به همین کد نیاز دارید.</p>
        <label for="feedback-receipt">کد پیگیری خصوصی</label>
        <input id="feedback-receipt" ref="receiptInput" :value="receipt.trackingCode" readonly dir="ltr">
        <button class="button" type="button" @click="copyCode">کپی کد پیگیری</button>
        <p v-if="copyMessage" role="status">{{ copyMessage }}</p>
      </template>
      <p>برای دیدن پاسخ، از بخش گزارش مشکل و پیشنهاد در تنظیمات استفاده کنید.</p>
    </div>
    <p v-else-if="!ready" role="status">در حال بررسی حساب…</p>
    <form v-else @submit.prevent="submit">
      <fieldset class="feedback-fields" :disabled="busy">
        <div v-if="quickArea">
          <h2>{{ informationAreas[quickArea] }}</h2>
          <details v-if="Object.keys(linkedContext).length" class="linked-context">
            <summary>{{ linkedContext.station || linkedContext.place || linkedContext.line ||
              linkedContext.screen || 'اطلاعات ثبت‌شده از صفحه' }}</summary>
            <dl class="feedback-context">
              <div v-for="(value, key) in linkedContext" :key="key">
                <dt>{{ feedbackFieldLabel(key) }}</dt><dd><bdi>{{ value }}</bdi></dd>
              </div>
            </dl>
          </details>
          <p v-if="tripReplay" class="feedback-hint">پیوند اجرای سفر با مبدأ، مقصد و زمان انتخاب‌شده همراه گزارش ذخیره می‌شود.</p>
        </div>
        <label v-else>چه چیزی می‌خواهید گزارش کنید؟
          <select v-model="kind" required @change="area = ''">
            <option value="" disabled>نوع گزارش را انتخاب کنید</option>
            <option v-for="(label, value) in feedbackKinds" :key="value" :value="value">{{ label }}</option>
          </select>
        </label>
        <template v-if="kind">
          <label v-if="!quickArea">{{ kind === 'information' ? 'چه اطلاعاتی اشتباه است؟' : 'مربوط به کدام بخش است؟ (اختیاری)' }}
            <select v-model="area" :required="kind === 'information'">
              <option value="" :disabled="kind === 'information'">بخش را انتخاب کنید</option>
              <option v-for="(label, value) in areas" :key="value" :value="value">{{ label }}</option>
            </select>
          </label>
          <template v-if="kind !== 'information' || topic">
            <p v-if="topic && !quickArea" class="feedback-hint">{{ informationHints[topic] }} جزئیاتی را که می‌دانید وارد کنید.</p>
            <div v-if="visibleFields.length && !quickArea" class="feedback-context">
              <label v-for="field in visibleFields" :key="field">{{ feedbackFieldLabel(field) }}
                <input v-model="fields[field]" maxlength="400" dir="auto">
              </label>
            </div>
            <label>{{ descriptionLabel }}
              <textarea ref="descriptionInput" v-model="description" rows="5" maxlength="4000" required dir="auto"></textarea>
            </label>
            <p v-if="area === 'account'" class="feedback-hint">رمز عبور و کدهای ورود یا بازیابی را وارد نکنید.</p>
            <label v-if="!user">ایمیل برای خبر دریافت پاسخ (اختیاری)
              <input v-model="email" type="email" autocomplete="email" maxlength="254" dir="ltr">
            </label>
            <p v-if="error" role="alert">{{ error }}</p>
            <button type="submit" class="button">{{ busy ? 'در حال ارسال…' : 'ارسال گزارش' }}</button>
          </template>
        </template>
      </fieldset>
    </form>
  </section>
</template>

<style scoped>
.feedback-form { margin-block-end: 14px; }
.feedback-fields, .feedback-fields label, .feedback-context { display: grid; gap: 8px; min-width: 0; }
.feedback-fields { gap: 16px; border: 0; margin: 0; padding: 0; }
.feedback-context { grid-template-columns: repeat(auto-fit, minmax(min(100%, 200px), 1fr)); gap: 12px; }
.feedback-fields :is(input, select, textarea) {
  min-width: 0; min-height: 44px; width: 100%; padding: 8px 10px; border-radius: 12px;
  border: 1px solid var(--border); background: var(--canvas); color: var(--ink); font: inherit;
}
.feedback-fields textarea { resize: vertical; }
.feedback-fields :is(p, h2) { margin: 0; }
.feedback-hint { color: var(--muted); }
.linked-context summary { cursor: pointer; margin-block: 8px; }
.linked-context dd { margin: 0; overflow-wrap: anywhere; }
.linked-context dt { color: var(--muted); }
</style>
