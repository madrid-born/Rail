<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref, watch } from 'vue';
import FeedbackReportDetails from './FeedbackReportDetails.vue';
import {
  featureAreas, feedbackAreaLabel, feedbackDate, feedbackError, feedbackKinds, feedbackPageSize, feedbackRequest, informationAreas,
} from '../services/feedback';
import type { AdminFeedbackDetails, FeedbackKind, FeedbackPage } from '../services/feedback';

const status = ref('new');
const kind = ref<FeedbackKind | ''>('');
const area = ref('');
const areas = computed(() => kind.value === 'information' ? informationAreas
  : kind.value ? featureAreas : { ...featureAreas, ...informationAreas });
const offset = ref(0);
const page = ref<FeedbackPage>();
const loading = ref(false);
const listError = ref('');
const detail = ref<AdminFeedbackDetails>();
const detailSection = ref<HTMLElement>();
const selected = ref('');
const busy = ref(false);
const detailError = ref('');
const confirmation = ref('');
const message = ref('');
let draft: { id: string; message: string } | undefined;
let listRequest: AbortController | undefined;
let detailRequest: AbortController | undefined;
const path = '/api/admin/feedback';
const emailStatuses = { sent: 'ایمیل اطلاع‌رسانی ارسال شد', unconfirmed: 'ارسال ایمیل تأیید نشد' };

async function load(nextOffset = 0) {
  listRequest?.abort();
  const request = new AbortController();
  listRequest = request;
  loading.value = true;
  listError.value = '';
  const query = new URLSearchParams({ status: status.value, offset: String(nextOffset) });
  if (kind.value) query.set('kind', kind.value);
  if (area.value) query.set('area', area.value);
  try {
    const result = await feedbackRequest<FeedbackPage>(`${path}?${query}`, true,
      AbortSignal.any([request.signal, AbortSignal.timeout(25_000)]));
    if (request.signal.aborted) return;
    if (!result.items.length && nextOffset > 0) { await load(nextOffset - feedbackPageSize); return; }
    offset.value = nextOffset;
    page.value = result;
  } catch (reason) {
    if (!request.signal.aborted) listError.value = feedbackError(reason);
  } finally {
    if (listRequest === request) loading.value = false;
  }
}

async function detailAction(id: string, action?: 'read' | 'replies') {
  detailRequest?.abort();
  const request = new AbortController();
  detailRequest = request;
  busy.value = true;
  detailError.value = '';
  confirmation.value = '';
  const target = `${path}/${id}`;
  const signal = AbortSignal.any([request.signal, AbortSignal.timeout(80_000)]);
  try {
    if (action === 'read') {
      await feedbackRequest(`${target}/read`, true, signal, 'PUT');
      if (request.signal.aborted) return;
      confirmation.value = 'گزارش به‌عنوان خوانده‌شده ثبت شد.';
    }
    if (action === 'replies') {
      const text = message.value.trim();
      if (!text) { detailError.value = 'متن پاسخ را بنویسید.'; return; }
      if (draft?.message !== text) draft = { id: crypto.randomUUID(), message: text };
      await feedbackRequest(`${target}/replies`, true, signal, 'POST', draft);
      if (request.signal.aborted) return;
      message.value = '';
      draft = undefined;
      confirmation.value = 'پاسخ ثبت شد.';
    }
    if (action) void load(offset.value);
    const result = await feedbackRequest<AdminFeedbackDetails>(target, true, signal);
    if (!request.signal.aborted) {
      detail.value = result;
      await nextTick();
      if (!request.signal.aborted) detailSection.value?.focus();
    }
  } catch (reason) {
    if (!request.signal.aborted) detailError.value = feedbackError(reason);
  } finally {
    if (detailRequest === request) busy.value = false;
  }
}

function open(id: string) {
  if (selected.value !== id) {
    selected.value = id;
    detail.value = undefined;
    message.value = '';
    draft = undefined;
  }
  void detailAction(id);
}

watch([status, kind, area], () => { page.value = undefined; offset.value = 0; void load(); }, { immediate: true });
onBeforeUnmount(() => { listRequest?.abort(); detailRequest?.abort(); });
</script>

<template>
  <div class="admin-heading">
    <h2>صندوق گزارش‌ها</h2>
    <button class="text-button" type="button" :disabled="loading" @click="load(offset)">تازه‌سازی</button>
  </div>
  <div class="admin-grid">
    <label>وضعیت
      <select v-model="status">
        <option value="new">خوانده‌نشده‌ها</option><option value="read">خوانده‌شده‌ها</option><option value="all">همه</option>
      </select>
    </label>
    <label>نوع
      <select v-model="kind" @change="area = ''">
        <option value="">همه</option>
        <option v-for="(label, value) in feedbackKinds" :key="value" :value="value">{{ label }}</option>
      </select>
    </label>
    <label>بخش
      <select v-model="area">
        <option value="">همه</option>
        <option v-for="(label, value) in areas" :key="value" :value="value">{{ label }}</option>
      </select>
    </label>
  </div>
  <p v-if="loading" role="status">در حال دریافت گزارش‌ها…</p>
  <p v-if="listError" class="admin-error" role="alert">{{ listError }}</p>
  <p v-if="page && !page.items.length">گزارشی در این فهرست نیست.</p>
  <ul v-else-if="page" class="admin-list">
    <li v-for="item in page.items" :key="item.id">
      <button type="button" class="admin-row" :aria-pressed="selected === item.id" :disabled="busy" @click="open(item.id)">
        <span>
          <strong>{{ feedbackKinds[item.kind] }}<template v-if="item.area"> · {{ feedbackAreaLabel(item.kind, item.area) }}</template></strong>
          <span dir="auto">{{ item.preview }}</span>
          <small>{{ feedbackDate.format(new Date(item.createdAtUtc)) }}<template v-if="item.replyCount"> · پاسخ دارد</template></small>
        </span>
        <span class="admin-status">{{ item.readAtUtc ? 'خوانده‌شده' : 'جدید' }}</span>
      </button>
    </li>
  </ul>
  <nav v-if="page && (offset || page.hasMore)" class="admin-actions" aria-label="صفحه‌های صندوق گزارش">
    <button type="button" class="text-button" :disabled="loading || !offset" @click="load(offset - feedbackPageSize)">قبلی</button>
    <button type="button" class="text-button" :disabled="loading || !page.hasMore" @click="load(offset + feedbackPageSize)">بعدی</button>
  </nav>

  <p v-if="busy" role="status">در حال انجام درخواست…</p>
  <p v-if="detailError" class="admin-error" role="alert">{{ detailError }}</p>
  <p v-if="confirmation" role="status">{{ confirmation }}</p>
  <section v-if="detail" ref="detailSection" class="admin-stack admin-callout" aria-label="جزئیات گزارش" tabindex="-1">
    <FeedbackReportDetails :report="detail.report" show-trip-link />
    <div class="admin-stack">
      <h3>فرستنده</h3>
      <div v-if="detail.reporter">
        <p v-if="detail.reporter.displayName">نام نمایشی · <bdi>{{ detail.reporter.displayName }}</bdi></p>
        <p>نام کاربری · <bdi>{{ detail.reporter.userName || '—' }}</bdi></p>
        <p>ایمیل · <bdi>{{ detail.reporter.email || '—' }}</bdi></p>
        <p>شناسهٔ حساب · <bdi>{{ detail.reporter.id }}</bdi></p>
      </div>
      <p v-else-if="detail.isGuest">مهمان<template v-if="detail.guestEmail"> · <bdi>{{ detail.guestEmail }}</bdi></template></p>
      <p v-else>حساب فرستنده در دسترس نیست.</p>
      <p>شناسهٔ گزارش · <bdi>{{ detail.report.id }}</bdi></p>
      <p v-if="detail.report.readAtUtc">زمان خواندن · {{ feedbackDate.format(new Date(detail.report.readAtUtc)) }}</p>
      <p v-if="detail.readById">شناسهٔ ادمین بررسی‌کننده · <bdi>{{ detail.readById }}</bdi></p>
      <button v-if="!detail.report.readAtUtc" type="button" class="button" :disabled="busy"
        @click="detailAction(detail.report.id, 'read')">علامت‌گذاری به‌عنوان خوانده‌شده</button>
    </div>
    <h3>پاسخ‌ها</h3>
    <p v-if="!detail.replies.length">هنوز پاسخی ثبت نشده است.</p>
    <article v-for="(reply, index) in detail.replies" :key="index" class="admin-report-row">
      <time :datetime="reply.createdAtUtc">{{ feedbackDate.format(new Date(reply.createdAtUtc)) }}</time>
      <p class="reply-body" dir="auto">{{ reply.message }}</p>
      <small v-if="reply.emailStatus">{{ emailStatuses[reply.emailStatus] }}</small>
    </article>
    <form v-if="detail.reporter || detail.isGuest" class="admin-stack" @submit.prevent="detailAction(selected, 'replies')">
      <label>پاسخ به فرستنده
        <textarea v-model="message" rows="4" required maxlength="4000" dir="auto" :disabled="busy"></textarea>
      </label>
      <p v-if="detail.guestEmail">پاسخ با کد پیگیری دیده می‌شود. خبر دریافت پاسخ به ایمیل مهمان ارسال می‌شود.</p>
      <p v-else-if="detail.isGuest">مهمان با کد پیگیری پاسخ را می‌بیند.</p>
      <p v-else>کاربر پاسخ را در بخش پیگیری گزارش‌ها می‌بیند.</p>
      <button type="submit" class="button" :disabled="busy">ارسال پاسخ</button>
    </form>
  </section>
</template>

<style scoped>
.admin-row[aria-pressed="true"] { border-color: var(--teal); }
.reply-body { white-space: pre-wrap; overflow-wrap: anywhere; }
</style>
