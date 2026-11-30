<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { adminError, adminRequest, kinds, managePath, noticePath, number, statuses } from '../services/admin';
import type { NoticeDetails, NoticePage } from '../services/admin';
import AdminNoticeForm from './AdminNoticeForm.vue';

const controller = new AbortController();
onBeforeUnmount(() => controller.abort());
const counts = ref<Partial<Record<keyof typeof statuses, number>>>({});
const result = ref<NoticePage>();
const pageSize = 10;
const page = ref(1);
const search = ref('');
const status = ref('');
const kind = ref('');
let filters = new URLSearchParams();
const busy = ref(false);
const error = ref('');
const feedback = ref('');
const selected = ref<NoticeDetails>();
const mode = ref<'new' | 'view' | 'edit'>();
const confirmArchive = ref(false);

async function load(nextPage: number) {
  busy.value = true;
  error.value = '';
  const query = new URLSearchParams(filters);
  query.set('page', String(nextPage));
  query.set('pageSize', String(pageSize));
  try {
    const [rows, summary] = await Promise.all([
      adminRequest<NoticePage>(`${noticePath}?${query}`, controller.signal),
      adminRequest<typeof counts.value>(`${noticePath}/summary`, controller.signal),
    ]);
    result.value = rows;
    counts.value = summary;
    page.value = nextPage;
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    busy.value = false;
  }
}

function applyFilters() {
  filters = new URLSearchParams();
  if (search.value.trim()) filters.set('search', search.value.trim());
  if (kind.value) filters.set('kind', kind.value);
  if (status.value) filters.set('status', status.value);
  result.value = undefined;
  void load(1);
}

async function showNotice(id: string) {
  busy.value = true;
  error.value = '';
  feedback.value = '';
  confirmArchive.value = false;
  try {
    selected.value = await adminRequest<NoticeDetails>(`${noticePath}/${id}`, controller.signal);
    mode.value = 'view';
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    busy.value = false;
  }
}

function closeNotice() {
  mode.value = undefined;
  selected.value = undefined;
  confirmArchive.value = false;
  error.value = '';
}

async function saved(message: string) {
  closeNotice();
  feedback.value = message;
  await load(1);
}

async function archive() {
  const notice = selected.value;
  if (!notice) return;
  busy.value = true;
  error.value = '';
  confirmArchive.value = false;
  try {
    await adminRequest<void>(`${managePath}/${notice.id}?revision=${notice.revision}`, controller.signal, 'DELETE');
    await saved('اطلاعیه بایگانی شد.');
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    busy.value = false;
  }
}

onMounted(() => void load(1));
</script>

<template>
  <div class="admin-stack">
    <p v-if="error" class="admin-error" role="alert">{{ error }}</p>
    <p v-if="feedback" role="status">{{ feedback }}</p>
    <template v-if="mode">
      <div class="admin-heading">
        <h3>{{ mode === 'new' ? 'اطلاعیهٔ جدید' : mode === 'edit' ? 'ویرایش اطلاعیه' : 'جزئیات اطلاعیه' }}</h3>
        <button v-if="mode === 'view'" type="button" class="text-button" :disabled="busy" @click="closeNotice">بازگشت به فهرست</button>
      </div>
      <template v-if="mode === 'view' && selected">
        <div class="admin-actions">
          <span class="admin-status">{{ statuses[selected.status] }}</span>
          <span>گیرندگان منتخب {{ number.format(selected.targetUserIds.length) }}</span>
          <span>رد کردن در حساب‌ها {{ number.format(selected.accountDismissalCount) }}</span>
        </div>
        <div class="admin-actions">
          <button v-if="selected.status !== 'Archived'" type="button" class="button" :disabled="busy" @click="mode = 'edit'; confirmArchive = false">ویرایش</button>
          <button v-if="selected.status !== 'Archived' && !confirmArchive" type="button" class="text-button" :disabled="busy" @click="confirmArchive = true">بایگانی</button>
          <button type="button" class="text-button" :disabled="busy" @click="showNotice(selected.id)">دریافت آخرین جزئیات</button>
        </div>
        <div v-if="confirmArchive" class="admin-callout">
          <p>این اطلاعیه از فهرست قابل نمایش در برنامه خارج می‌شود. بایگانی شود؟</p>
          <div class="admin-actions">
            <button type="button" class="button" @click="archive">تأیید بایگانی</button>
            <button type="button" class="text-button" @click="confirmArchive = false">انصراف</button>
          </div>
        </div>
      </template>
      <AdminNoticeForm :key="(selected?.revision ?? 'new') + mode" :notice="selected" :readonly="mode === 'view'"
        @saved="saved" @cancel="closeNotice" />
    </template>
    <template v-else>
      <div class="admin-heading">
        <h3>داشبورد اطلاعیه‌ها</h3>
        <button type="button" class="button" :disabled="busy" @click="feedback = ''; error = ''; mode = 'new'">اطلاعیهٔ جدید</button>
      </div>
      <dl v-if="result" class="admin-metrics" aria-label="تعداد اطلاعیه‌ها بر اساس وضعیت">
        <div v-for="(label, value) in statuses" :key="value">
          <dt>{{ label }}</dt><dd>{{ number.format(counts[value] ?? 0) }}</dd>
        </div>
      </dl>
      <form class="admin-grid" @submit.prevent="applyFilters">
        <label>جست‌وجو<input v-model="search" maxlength="160" type="search" placeholder="عنوان یا متن"></label>
        <label>وضعیت<select v-model="status"><option value="">همهٔ وضعیت‌ها</option><option v-for="(label, value) in statuses" :key="value" :value="value">{{ label }}</option></select></label>
        <label>نوع<select v-model="kind"><option value="">همهٔ انواع</option><option v-for="(label, value) in kinds" :key="value" :value="value">{{ label }}</option></select></label>
        <button type="submit" class="button" :disabled="busy">نمایش نتایج</button>
      </form>
      <p v-if="busy" role="status">در حال دریافت اطلاعیه‌ها…</p>
      <p v-else-if="result && !result.items.length">اطلاعیه‌ای پیدا نشد.</p>
      <ul v-if="result?.items.length" class="admin-list">
        <li v-for="item in result.items" :key="item.id">
          <button type="button" class="admin-row" :disabled="busy" @click="showNotice(item.id)">
            <span><strong dir="auto">{{ item.title }}</strong><small>{{ kinds[item.kind] }}</small></span>
            <span class="admin-status">{{ statuses[item.status] }}</span>
          </button>
        </li>
      </ul>
      <nav v-if="result && result.total > pageSize" class="admin-actions" aria-label="صفحه‌های اطلاعیه‌ها">
        <button type="button" class="text-button" :disabled="busy || page === 1" @click="load(page - 1)">قبلی</button>
        <span>صفحهٔ {{ number.format(page) }} از {{ number.format(Math.ceil(result.total / pageSize)) }}</span>
        <button type="button" class="text-button" :disabled="busy || page * pageSize >= result.total" @click="load(page + 1)">بعدی</button>
      </nav>
    </template>
  </div>
</template>
