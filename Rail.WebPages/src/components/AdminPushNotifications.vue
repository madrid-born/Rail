<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue';
import { adminError, adminRequest, pushPath } from '../services/admin';
import { AuthError } from '../services/auth';

const controller = new AbortController();
const configured = ref<boolean>();
const checking = ref(false);
const title = ref('');
const message = ref('');
const confirming = ref(false);
const sending = ref(false);
const sent = ref(false);
const error = ref('');

onBeforeUnmount(() => controller.abort());
onMounted(checkStatus);

async function checkStatus() {
  if (checking.value) return;
  checking.value = true;
  configured.value = undefined;
  error.value = '';
  try {
    const status = await adminRequest<{ configured: boolean }>(`${pushPath}/status`, controller.signal);
    configured.value = status.configured === true;
  } catch (cause) {
    error.value = cause instanceof AuthError && cause.status === 404
      ? 'نسخهٔ در حال اجرای API از ارسال اعلان پشتیبانی نمی‌کند. API را به‌روزرسانی کنید و دوباره بررسی کنید.'
      : adminError(cause);
  } finally {
    checking.value = false;
  }
}

function review() {
  if (configured.value !== true || !title.value.trim() || !message.value.trim()) return;
  confirming.value = true;
  sent.value = false;
  error.value = '';
}

async function send() {
  if (configured.value !== true || !confirming.value || sending.value) return;
  sending.value = true;
  error.value = '';
  try {
    await adminRequest(`${pushPath}`, controller.signal, 'POST', {
      title: title.value.trim(), message: message.value.trim(),
    });
    sent.value = true;
    title.value = '';
    message.value = '';
  } catch (cause) {
    error.value = adminError(cause);
  } finally {
    sending.value = false;
    confirming.value = false;
  }
}
</script>

<template>
  <div class="admin-stack">
    <h3>ارسال اعلان پوش</h3>
    <p v-if="error" class="admin-error" role="alert">{{ error }}</p>
    <p v-if="sent" role="status">فایربیس اعلان را برای ارسال پذیرفت.</p>
    <p v-if="checking" role="status">در حال بررسی وضعیت ارسال…</p>
    <p v-else-if="configured === false">ارسال اعلان روی سرور پیکربندی نشده است.</p>
    <button v-if="configured !== true && !checking" type="button" class="text-button" @click="checkStatus">بررسی دوبارهٔ وضعیت ارسال</button>
    <form class="admin-stack" @submit.prevent="review">
      <fieldset class="admin-stack push-fields" :disabled="configured !== true || confirming || sending">
        <label>عنوان اعلان<input v-model="title" required maxlength="80" dir="auto"></label>
        <label>متن اعلان<textarea v-model="message" required maxlength="240" rows="3" dir="auto" /></label>
      </fieldset>
      <div v-if="confirming" class="admin-callout admin-stack">
        <p>این اعلان در دستگاه‌های اندرویدی که به ریل اجازهٔ نمایش اعلان داده‌اند نمایش داده می‌شود.</p>
        <div class="admin-actions">
          <button type="button" class="button" :disabled="sending" @click="send">{{ sending ? 'در حال ارسال…' : 'تأیید ارسال' }}</button>
          <button type="button" class="text-button" :disabled="sending" @click="confirming = false">انصراف</button>
        </div>
      </div>
      <div v-else class="admin-actions">
        <button type="submit" class="button" :disabled="configured !== true || !title.trim() || !message.trim()">مرور و ارسال</button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.push-fields { border: 0; margin: 0; padding: 0; min-inline-size: 0; }
</style>
