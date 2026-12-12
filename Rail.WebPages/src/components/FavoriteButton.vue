<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import AppIcon from './AppIcon.vue';
import { useAuth } from '../services/auth';
import { FavoriteType, listFavorites, removeFavorite, saveFavorite, type FavoriteTarget } from '../services/favorites';

const { target, canSave = true } = defineProps<{ target: FavoriteTarget; canSave?: boolean }>();
const { user, ready } = useAuth();
const route = useRoute();
const router = useRouter();
const favoriteId = ref<number>();
const busy = ref(false);
const loadFailed = ref(false);
const error = ref('');
const titleDialog = ref<HTMLDialogElement>();
const titleHeadingId = useId();
const titleInputId = useId();
const titleDraft = ref('');
const dialogError = ref('');
const label = computed(() => {
  if (favoriteId.value !== undefined) return 'حذف از ذخیره‌شده‌ها';
  return canSave ? 'افزودن به ذخیره‌شده‌ها' : 'بررسی وضعیت ذخیره';
});

async function load(signal?: AbortSignal) {
  const accountId = user.value?.id;
  const items = await listFavorites(signal);
  if (signal?.aborted || accountId !== user.value?.id) return;
  favoriteId.value = items.find(item => item.favoriteType === target.favoriteType
    && (target.favoriteType === FavoriteType.Station
      ? item.itemId === target.itemId
      : item.detailedJson === target.detailedJson))?.id;
  loadFailed.value = false;
}

watch(() => user.value?.id, async (id, _, cleanup) => {
  titleDialog.value?.close();
  favoriteId.value = undefined;
  error.value = '';
  loadFailed.value = false;
  busy.value = Boolean(id);
  if (!id) return;
  const controller = new AbortController();
  cleanup(() => controller.abort());
  try { await load(controller.signal); }
  catch {
    if (controller.signal.aborted) return;
    loadFailed.value = true;
    error.value = 'وضعیت ذخیره دریافت نشد.';
  } finally {
    if (!controller.signal.aborted) busy.value = false;
  }
}, { immediate: true });

async function toggle(title?: string) {
  if (busy.value) return;
  const accountId = user.value?.id;
  if (!accountId) {
    await router.push({ name: 'login', query: { returnTo: route.fullPath } });
    return;
  }
  busy.value = true;
  error.value = '';
  dialogError.value = '';
  try {
    if (loadFailed.value) await load();
    if (accountId !== user.value?.id) return;
    if (favoriteId.value !== undefined) {
      await removeFavorite(favoriteId.value);
      if (accountId === user.value?.id) favoriteId.value = undefined;
      return;
    }
    if (!canSave) return;
    if (target.favoriteType === FavoriteType.Navigation) {
      if (!title) {
        titleDraft.value = '';
        titleDialog.value?.showModal();
        return;
      }
      await saveFavorite({ ...target, title });
      titleDialog.value?.close();
    } else {
      await saveFavorite(target);
    }
    if (accountId !== user.value?.id) return;
    loadFailed.value = true;
    await load();
  } catch {
    if (accountId === user.value?.id) {
      if (titleDialog.value?.open) dialogError.value = 'مسیر ذخیره نشد. دوباره تلاش کنید.';
      else error.value = 'تغییر ذخیره‌شده‌ها ممکن نشد. دوباره تلاش کنید.';
    }
  } finally {
    if (accountId === user.value?.id) busy.value = false;
  }
}
</script>

<template>
  <div v-if="canSave || favoriteId !== undefined || loadFailed" class="favorite-action">
    <button class="favorite-button" type="button" :disabled="!ready || busy" :aria-pressed="favoriteId !== undefined"
      :aria-label="label" :title="label" @click="toggle()">
      <AppIcon name="heart" />
    </button>
    <p v-if="error" class="favorite-error" role="alert">{{ error }}</p>
    <dialog v-if="target.favoriteType === FavoriteType.Navigation" ref="titleDialog" class="title-dialog"
      :aria-labelledby="titleHeadingId" @cancel="busy && $event.preventDefault()">
      <h2 :id="titleHeadingId">ذخیرهٔ مسیر</h2>
      <form @submit.prevent="toggle(titleDraft.trim())">
        <label :for="titleInputId">عنوان مسیر</label>
        <input :id="titleInputId" v-model="titleDraft" type="text" dir="auto" maxlength="120" required autofocus
          :readonly="busy" />
        <p v-if="dialogError" role="alert">{{ dialogError }}</p>
        <div class="dialog-actions">
          <button class="button" type="submit" :disabled="busy || !titleDraft.trim()">ذخیره</button>
          <button class="text-button" type="button" :disabled="busy" @click="titleDialog?.close()">انصراف</button>
        </div>
      </form>
    </dialog>
  </div>
</template>

<style scoped>
.favorite-action {
  display: grid;
  justify-items: start;
  gap: 6px;
  margin-top: 20px;
}
.favorite-button {
  display: grid;
  place-items: center;
  width: 46px;
  height: 46px;
  border: 1px solid var(--border);
  border-radius: 14px;
  background: var(--surface);
  color: var(--teal);
  cursor: pointer;
}
.favorite-button:hover:not(:disabled), .favorite-button[aria-pressed="true"] { background: var(--active); }
.favorite-button[aria-pressed="true"] svg { fill: currentColor; }
.favorite-button:disabled { opacity: .6; cursor: default; }
.favorite-error { max-width: 22ch; text-align: end; font-size: .85rem; }
.title-dialog {
  width: min(420px, calc(100% - 32px));
  max-height: calc(100dvh - 32px);
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 24px;
  padding: 24px;
  background: var(--canvas);
  color: var(--ink);
  box-shadow: 0 20px 80px #102c3440;
}
.title-dialog::backdrop { background: #102c3466; backdrop-filter: blur(5px); }
.title-dialog form { display: grid; gap: 8px; }
.title-dialog input {
  width: 100%;
  min-height: 46px;
  border: 1px solid var(--border);
  border-radius: 12px;
  padding: 8px 12px;
  background: var(--surface);
  color: var(--ink);
  font: inherit;
}
.dialog-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 16px; margin-top: 6px; }
.dialog-actions .button { margin: 0; }
.dialog-actions button:disabled { opacity: .6; }
</style>
