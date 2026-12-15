<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import type { AppNotice } from '../composables/useAppNotices';
import ReportFlag from './ReportFlag.vue';

const props = defineProps<{
  notice: AppNotice;
  openLink: (notice: AppNotice) => Promise<boolean>;
}>();
const emit = defineEmits<{ shown: [notice: AppNotice]; dismiss: [notice: AppNotice, skipVersion?: boolean] }>();
const dialog = ref<HTMLDialogElement>();
const opening = ref(false);
const linkError = ref(false);
const mandatory = computed(() => props.notice.kind === 'MandatoryUpdate');
const optional = computed(() => props.notice.kind === 'OptionalUpdate');
const update = computed(() => mandatory.value || optional.value);

onMounted(() => {
  dialog.value?.showModal();
  emit('shown', props.notice);
});

function close(skipVersion = false) {
  if (!mandatory.value && !opening.value) emit('dismiss', props.notice, skipVersion);
}

async function followLink() {
  if (opening.value) return;
  const item = props.notice;
  opening.value = true;
  linkError.value = false;
  try {
    if (await props.openLink(item)) {
      if (!mandatory.value) emit('dismiss', item);
    } else {
      linkError.value = true;
    }
  } finally {
    opening.value = false;
  }
}
</script>

<template>
  <dialog ref="dialog" class="app-notice" aria-labelledby="notice-title"
    aria-describedby="notice-message" @cancel.prevent="close()">
    <p v-if="mandatory" class="notice-type">به‌روزرسانی اجباری</p>
    <p v-else-if="optional" class="notice-type">نسخهٔ جدید ریل</p>
    <h2 id="notice-title" dir="auto">{{ notice.title }}</h2>
    <p id="notice-message" dir="auto">{{ notice.message }}</p>
    <p v-if="update && notice.targetVersion" class="notice-version">نسخهٔ <bdi>{{ notice.targetVersion }}</bdi></p>
    <p v-if="linkError" role="alert">باز کردن پیوند انجام نشد. دوباره تلاش کنید.</p>
    <div class="notice-actions">
      <button v-if="notice.actionUrl" type="button" class="button" :disabled="opening" @click="followLink">
        {{ update ? 'به‌روزرسانی' : notice.actionLabel || 'باز کردن پیوند' }}
      </button>
      <template v-if="optional">
        <button type="button" class="text-button" :disabled="opening" @click="close()">بعداً یادآوری کن</button>
        <button type="button" class="text-button" :disabled="opening" @click="close(true)">رد کردن این نسخه</button>
      </template>
      <button v-else-if="!mandatory" type="button" :class="notice.actionUrl ? 'text-button' : 'button'"
        :disabled="opening" @click="close()">{{ notice.actionUrl ? 'بستن' : 'متوجه شدم' }}</button>
      <ReportFlag v-if="!opening" area="notice" screen="اطلاعیهٔ برنامه"
        :context="{ noticeId: notice.id, detail: notice.title, version: notice.targetVersion ?? undefined }"
        label="گزارش مشکل اطلاعیه" @click.left.exact="close()" />
    </div>
  </dialog>
</template>

<style scoped>
.app-notice {
  width: min(440px, calc(100% - 32px));
  max-height: calc(100% - 32px);
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 24px;
  padding: 24px;
  background: var(--canvas);
  color: var(--ink);
  box-shadow: 0 20px 80px #102c3440;
}
.app-notice::backdrop { background: #102c3466; backdrop-filter: blur(5px); }
.app-notice h2 { margin: 0 0 8px; overflow-wrap: anywhere; }
.app-notice p { margin: 0 0 12px; line-height: 1.8; overflow-wrap: anywhere; }
#notice-message { white-space: pre-wrap; }
.notice-type { color: var(--teal); font-weight: 700; }
.notice-version { color: var(--muted); }
.notice-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 16px; }
.notice-actions .button { margin: 0; }
</style>
