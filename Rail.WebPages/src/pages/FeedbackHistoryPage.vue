<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref, watch } from 'vue';
import PageHeading from '../components/PageHeading.vue';
import FeedbackReportDetails from '../components/FeedbackReportDetails.vue';
import { useAuth } from '../services/auth';
import { feedbackAreaLabel, feedbackDate, feedbackError, feedbackKinds, feedbackPageSize, feedbackRequest } from '../services/feedback';
import type { FeedbackDetails, FeedbackPage } from '../services/feedback';

const { ready, user } = useAuth();
const page = ref<FeedbackPage>();
const offset = ref(0);
const report = ref<FeedbackDetails>();
const reportSection = ref<HTMLElement>();
const code = ref('');
const busy = ref(false);
const error = ref('');
let active: AbortController | undefined;

async function load(path: string, signedIn: boolean, guest?: { id: string; code: string }, nextOffset?: number) {
  active?.abort();
  const request = new AbortController();
  active = request;
  busy.value = true;
  error.value = '';
  const signal = AbortSignal.any([request.signal, AbortSignal.timeout(25_000)]);
  try {
    if (nextOffset !== undefined) {
      const result = await feedbackRequest<FeedbackPage>(`${path}?offset=${nextOffset}`, signedIn, signal);
      if (!request.signal.aborted) { page.value = result; offset.value = nextOffset; }
    } else {
      const result = await feedbackRequest<FeedbackDetails>(path, signedIn, signal, guest ? 'POST' : 'GET', guest);
      if (!request.signal.aborted) {
        report.value = result;
        await nextTick();
        if (!request.signal.aborted) reportSection.value?.focus();
      }
    }
  } catch (reason) {
    if (!request.signal.aborted) error.value = feedbackError(reason);
  } finally {
    if (active === request) busy.value = false;
  }
}

function list(nextOffset = 0) { return load('/api/feedback/mine', true, undefined, nextOffset); }
function details(id: string) { return load(`/api/feedback/mine/${id}`, true); }
const guid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;
function guestLookup() {
  report.value = undefined;
  const [id, secret, extra] = code.value.trim().split('.');
  if (!id || !secret || extra !== undefined || !guid.test(id) || !guid.test(secret)) {
    error.value = 'کد کامل پیگیری را که هنگام ثبت گزارش دریافت کردید وارد کنید.';
    return;
  }
  return load('/api/feedback/guest', false, { id, code: secret });
}

watch([ready, () => user.value?.id], ([initialized, id]) => {
  active?.abort();
  busy.value = false;
  page.value = undefined;
  report.value = undefined;
  code.value = '';
  error.value = '';
  offset.value = 0;
  if (initialized && id) void list();
}, { immediate: true });
onBeforeUnmount(() => active?.abort());
</script>

<template>
  <PageHeading title="پیگیری گزارش‌ها" />
  <section class="card history" dir="rtl">
    <template v-if="ready">
      <form class="guest-lookup" @submit.prevent="guestLookup">
        <label for="guest-code">کد پیگیری گزارش مهمان</label>
        <input id="guest-code" v-model="code" dir="ltr" maxlength="73" autocomplete="off" required>
        <button class="button" type="submit" :disabled="busy">مشاهدهٔ گزارش مهمان</button>
      </form>
      <template v-if="user">
        <h2>گزارش‌های حساب من</h2>
        <p v-if="page && !page.items.length">گزارشی با این حساب ثبت نشده است.</p>
        <ul v-else-if="page" class="history-list">
          <li v-for="item in page.items" :key="item.id">
            <button type="button" class="history-row" :disabled="busy" @click="details(item.id)">
              <strong>{{ feedbackKinds[item.kind] }}<template v-if="item.area"> · {{ feedbackAreaLabel(item.kind, item.area) }}</template></strong>
              <span dir="auto">{{ item.preview }}</span>
              <small>{{ feedbackDate.format(new Date(item.createdAtUtc)) }} · {{ item.replyCount ? 'پاسخ دارد' : 'در انتظار پاسخ' }}</small>
            </button>
          </li>
        </ul>
        <nav v-if="page && (offset || page.hasMore)" class="history-nav" aria-label="صفحه‌های گزارش‌ها">
          <button type="button" class="text-button" :disabled="busy || offset === 0" @click="list(offset - feedbackPageSize)">قبلی</button>
          <button type="button" class="text-button" :disabled="busy || !page.hasMore" @click="list(offset + feedbackPageSize)">بعدی</button>
        </nav>
        <button v-else-if="!page && error && !busy" type="button" class="text-button" @click="list()">تلاش دوباره</button>
      </template>
    </template>
    <p v-if="busy || !ready" role="status">در حال دریافت…</p>
    <p v-if="error" role="alert">{{ error }}</p>
  </section>
  <section v-if="report" ref="reportSection" class="card history" aria-label="جزئیات گزارش" tabindex="-1" dir="rtl">
    <FeedbackReportDetails :report="report" />
    <h3>پاسخ‌های ادمین</h3>
    <p v-if="!report.replies.length">هنوز پاسخی ثبت نشده است.</p>
    <article v-for="(reply, index) in report.replies" :key="index" class="history-reply">
      <time :datetime="reply.createdAtUtc">{{ feedbackDate.format(new Date(reply.createdAtUtc)) }}</time>
      <p dir="auto">{{ reply.message }}</p>
    </article>
  </section>
</template>

<style scoped>
.history { display: grid; gap: 12px; margin-block-end: 14px; }
.history :is(h2, h3, p) { margin: 0; }
.guest-lookup { display: grid; grid-template-columns: 1fr auto; align-items: end; gap: 8px; }
.guest-lookup > label { grid-column: 1 / -1; }
.guest-lookup input, .history-row {
  min-width: 0; padding: 8px 10px; min-height: 44px; border: 1px solid var(--border);
  border-radius: 12px; color: var(--ink); background: var(--canvas); font: inherit;
}
.guest-lookup .button { margin: 0; }
.history-list { padding: 0; margin: 0; display: grid; gap: 8px; list-style: none; }
.history-row { display: grid; gap: 4px; width: 100%; text-align: start; overflow-wrap: anywhere; }
.history-row small, .history-reply time { color: var(--muted); }
.history-nav { display: flex; gap: 16px; }
.history-reply { border-block-start: 1px solid var(--border); padding-block-start: 8px; }
.history-reply p { white-space: pre-wrap; overflow-wrap: anywhere; }
@media (max-width: 520px) { .guest-lookup { grid-template-columns: 1fr; } }
</style>
