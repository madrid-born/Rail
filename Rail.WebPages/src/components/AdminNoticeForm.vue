<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref } from 'vue';
import { adminError, adminRequest, audiences, kinds, managePath, noticePath, platforms, rules } from '../services/admin';
import type { NoticeDetails, NoticeInput, Recipient } from '../services/admin';

const props = defineProps<{ notice?: NoticeDetails; readonly: boolean }>();
const emit = defineEmits<{ saved: [message: string]; cancel: [] }>();
const notice = props.notice;
const form = reactive<NoticeInput>(notice ? { ...notice, targetUserIds: [...notice.targetUserIds] } : {
  kind: 'Announcement', audience: 'Everyone', displayRule: 'EveryLaunch', platform: null,
  title: '', message: '', actionLabel: null, actionUrl: null, targetVersion: null,
  minimumSupportedVersion: null, targetUserIds: [], priority: 0, enabled: false, startsAtUtc: null, endsAtUtc: null,
});

function localTime(iso: string | null) {
  if (!iso) return '';
  const date = new Date(iso);
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

const starts = ref(localTime(form.startsAtUtc));
const ends = ref(localTime(form.endsAtUtc));
function timestamp(value: string, original: string | null) {
  return value === localTime(original) ? original : value ? new Date(value).toISOString() : null;
}

const update = computed(() => form.kind === 'OptionalUpdate' || form.kind === 'MandatoryUpdate');
const accountRule = computed(() => form.audience === 'SignedIn' || form.audience === 'SelectedUsers');
const term = ref('');
const found = ref<Recipient[]>();
const emails = ref<Record<string, string>>({});
const searching = ref(false);
const saving = ref(false);
const error = ref('');
const recipientError = ref('');
const controller = new AbortController();
onBeforeUnmount(() => controller.abort());

function changeAudience() {
  if (!accountRule.value && form.displayRule === 'OncePerAccount') form.displayRule = 'EveryLaunch';
}

async function searchRecipients() {
  const search = term.value.trim();
  if (search.length < 3 || searching.value) return;
  searching.value = true;
  recipientError.value = '';
  found.value = undefined;
  try {
    found.value = await adminRequest<Recipient[]>(`${noticePath}/recipients?${new URLSearchParams({ search })}`, controller.signal);
    for (const recipient of found.value) {
      if (recipient.email) emails.value[recipient.userId] = recipient.email;
    }
  } catch (cause) {
    recipientError.value = adminError(cause);
  } finally {
    searching.value = false;
  }
}

async function save() {
  if (props.readonly || saving.value) return;
  error.value = '';
  if (!form.title.trim() || !form.message.trim()) {
    error.value = 'عنوان و متن اطلاعیه را وارد کنید.';
    return;
  }
  if (!update.value && form.audience === 'SelectedUsers' && !form.targetUserIds.length) {
    error.value = 'دست‌کم یک گیرنده انتخاب کنید.';
    return;
  }
  const startsAtUtc = timestamp(starts.value, form.startsAtUtc);
  const endsAtUtc = timestamp(ends.value, form.endsAtUtc);
  if (startsAtUtc && endsAtUtc && Date.parse(startsAtUtc) >= Date.parse(endsAtUtc)) {
    error.value = 'زمان پایان باید بعد از زمان شروع باشد.';
    return;
  }

  saving.value = true;
  try {
    const body: NoticeInput = {
      kind: form.kind,
      audience: update.value ? 'Everyone' : form.audience,
      displayRule: update.value ? null : form.displayRule ?? 'EveryLaunch',
      platform: form.platform,
      title: form.title.trim(),
      message: form.message.trim(),
      actionLabel: form.actionLabel?.trim() || null,
      actionUrl: form.actionUrl?.trim() || null,
      targetVersion: update.value ? form.targetVersion?.trim() || null : null,
      minimumSupportedVersion: form.kind === 'MandatoryUpdate' ? form.minimumSupportedVersion?.trim() || null : null,
      targetUserIds: !update.value && form.audience === 'SelectedUsers' ? [...form.targetUserIds] : [],
      priority: form.priority,
      enabled: form.enabled,
      startsAtUtc,
      endsAtUtc,
    };
    const path = notice ? `${managePath}/${notice.id}?revision=${notice.revision}` : managePath;
    await adminRequest(path, controller.signal, notice ? 'PUT' : 'POST', body);
    emit('saved', body.enabled ? 'اطلاعیه ذخیره شد.' : 'اطلاعیه به‌صورت غیرفعال ذخیره شد.');
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <form class="admin-stack" @submit.prevent="save">
    <fieldset class="admin-grid" :disabled="readonly || saving">
      <label>نوع اطلاعیه<select v-model="form.kind"><option v-for="(label, value) in kinds" :key="value" :value="value">{{ label }}</option></select></label>
      <label>سکو<select v-model="form.platform" :required="update"><option :value="null" :disabled="update">همهٔ سکوها</option><option v-for="(label, value) in platforms" :key="value" :value="value">{{ label }}</option></select></label>
      <template v-if="!update">
        <label>مخاطبان<select v-model="form.audience" @change="changeAudience"><option v-for="(label, value) in audiences" :key="value" :value="value">{{ label }}</option></select></label>
        <label>دفعات نمایش<select v-model="form.displayRule"><option v-if="!form.displayRule" :value="null">پیش‌فرض</option><option v-for="(label, value) in rules" :key="value" :value="value" :disabled="value === 'OncePerAccount' && !accountRule">{{ label }}</option></select></label>
      </template>
      <p v-else class="admin-wide">مخاطبان این به‌روزرسانی همهٔ کاربران سکوی انتخاب‌شده هستند.</p>
      <div v-if="!update && form.audience === 'SelectedUsers'" class="admin-wide admin-stack">
        <label v-if="!readonly">جست‌وجوی گیرنده
          <input v-model="term" dir="ltr" maxlength="256" placeholder="ایمیل یا شناسهٔ حساب" @keydown.enter.prevent="searchRecipients">
        </label>
        <button v-if="!readonly" type="button" class="text-button" :disabled="term.trim().length < 3 || searching" @click="searchRecipients">
          {{ searching ? 'در حال جست‌وجو…' : 'جست‌وجوی حساب‌ها' }}
        </button>
        <p v-if="recipientError" class="admin-error" role="alert">{{ recipientError }}</p>
        <p v-if="found && !found.length">حسابی پیدا نشد.</p>
        <ul v-if="found?.length" class="admin-list">
          <li v-for="person in found" :key="person.userId" class="admin-row">
            <bdi>{{ person.email || person.userId }}</bdi>
            <button type="button" class="text-button" :disabled="form.targetUserIds.includes(person.userId) || form.targetUserIds.length >= 500"
              @click="form.targetUserIds.push(person.userId)">افزودن</button>
          </li>
        </ul>
        <div v-if="form.targetUserIds.length">
          <strong>گیرندگان منتخب</strong>
          <ul class="admin-list">
            <li v-for="(id, index) in form.targetUserIds" :key="id" class="admin-row">
              <bdi>{{ emails[id] || id }}</bdi>
              <button v-if="!readonly" type="button" class="text-button" @click="form.targetUserIds.splice(index, 1)">حذف</button>
            </li>
          </ul>
        </div>
      </div>
      <label class="admin-wide">عنوان<input v-model="form.title" required maxlength="160" dir="auto"></label>
      <label class="admin-wide">متن<textarea v-model="form.message" required maxlength="4000" rows="4" dir="auto" /></label>
      <label>عنوان دکمه<input v-model="form.actionLabel" maxlength="80" :required="!update && !!form.actionUrl?.trim()" dir="auto"></label>
      <label>پیوند HTTPS<input v-model="form.actionUrl" type="url" pattern="https://.+" maxlength="2048" :required="update || !!form.actionLabel?.trim()" dir="ltr"></label>
      <label v-if="update">نسخهٔ جدید<input v-model="form.targetVersion" required pattern="[0-9]+(\.[0-9]+){1,3}" maxlength="43" placeholder="2.3.0" dir="ltr"></label>
      <label v-if="form.kind === 'MandatoryUpdate'">حداقل نسخه<input v-model="form.minimumSupportedVersion" required pattern="[0-9]+(\.[0-9]+){1,3}" maxlength="43" placeholder="2.1.0" dir="ltr"></label>
      <label>شروع (به وقت دستگاه)<input v-model="starts" type="datetime-local" dir="ltr"></label>
      <label>پایان (به وقت دستگاه)<input v-model="ends" type="datetime-local" dir="ltr"></label>
      <label>اولویت<input v-model.number="form.priority" type="number" required min="-2147483648" max="2147483647" step="1" dir="ltr"></label>
      <label class="admin-check"><input v-model="form.enabled" type="checkbox">فعال</label>
    </fieldset>
    <p v-if="error" class="admin-error" role="alert">{{ error }}</p>
    <div v-if="!readonly" class="admin-actions">
      <button type="submit" class="button" :disabled="saving">{{ saving ? 'در حال ذخیره…' : 'ذخیرهٔ اطلاعیه' }}</button>
      <button type="button" class="text-button" :disabled="saving" @click="emit('cancel')">انصراف</button>
    </div>
  </form>
</template>
