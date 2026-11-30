<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { bridge } from '../services/auth';

const states = ['enabled', 'disabled', 'blocked', 'enabled-blocked'] as const;
const status = ref<typeof states[number]>();
const enabled = computed(() => status.value === 'enabled' || status.value === 'enabled-blocked');
const blocked = computed(() => status.value === 'blocked' || status.value === 'enabled-blocked');
const busy = ref(false);
const error = ref('');
let native: Awaited<ReturnType<typeof bridge>>;

function setStatus(value: unknown) {
  status.value = states.find(state => state === value);
}

async function refresh() {
  if (busy.value || document.visibilityState !== 'visible') return;
  try { setStatus(await native?.InvokeDotNet('ReadPushNotificationStatus')); }
  catch { /* Leave the previous preference visible when the bridge is unavailable. */ }
}

onMounted(async () => {
  document.addEventListener('visibilitychange', refresh);
  try { native = await bridge(); await refresh(); }
  catch { /* The control is available only in a configured native app. */ }
});
onBeforeUnmount(() => document.removeEventListener('visibilitychange', refresh));

async function toggle() {
  if (!native || busy.value) return;
  busy.value = true;
  error.value = '';
  try { setStatus(await native.InvokeDotNet('SetPushNotifications', [!enabled.value])); }
  catch { error.value = 'تغییر وضعیت اعلان‌ها انجام نشد.'; }
  finally { busy.value = false; }
}

async function openDeviceSettings() {
  try { await native?.InvokeDotNet('OpenPushNotificationSettings'); }
  catch { error.value = 'باز کردن تنظیمات دستگاه انجام نشد.'; }
}
</script>

<template>
  <div v-if="status" class="setting-row">
    <div>
      <strong>اعلان‌های برنامه</strong>
      <p>دریافت اعلان‌های ریل حتی وقتی برنامه باز نیست</p>
      <p v-if="blocked">اجازهٔ اعلان را در تنظیمات دستگاه بررسی کنید.</p>
      <p v-if="error" role="alert">{{ error }}</p>
    </div>
    <div class="push-setting-actions">
      <button v-if="blocked" type="button" class="text-button" @click="openDeviceSettings">تنظیمات دستگاه</button>
      <button v-if="enabled || !blocked" type="button" class="text-button" :disabled="busy" @click="toggle">
        {{ enabled ? 'غیرفعال کردن اعلان‌ها' : 'فعال کردن اعلان‌ها' }}
      </button>
    </div>
  </div>
</template>

<style scoped>
.push-setting-actions { display: flex; flex-wrap: wrap; gap: 0 12px; }
</style>
