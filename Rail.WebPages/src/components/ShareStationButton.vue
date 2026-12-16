<script setup lang="ts">
import { nextTick, ref } from 'vue';
import AppIcon from './AppIcon.vue';
import { bridge } from '../services/auth';
import { stationShareUrl } from '../services/stationLinks';

const props = defineProps<{ stationId: string; lineId?: number; stationName: string }>();
const busy = ref(false);
const copied = ref(false);
const manualUrl = ref('');
const linkField = ref<HTMLInputElement>();

async function share() {
  busy.value = true;
  copied.value = false;
  manualUrl.value = '';
  const url = stationShareUrl(props.stationId, props.lineId);
  const title = `ایستگاه ${props.stationName}`;
  try {
    const native = await bridge();
    if (native) {
      try {
        copied.value = await native.InvokeDotNet('ShareStationLink', [url, title]) === true;
        return;
      } catch (error) {
        console.warn('Native station sharing failed.', error);
      }
    }
    if (navigator.share) {
      try {
        await navigator.share({ title, url });
        return;
      } catch (error) {
        if (error instanceof DOMException && error.name === 'AbortError') return;
      }
    }
    if (!navigator.clipboard) throw new Error('Clipboard unavailable');
    await navigator.clipboard.writeText(url);
    copied.value = true;
  } catch {
    manualUrl.value = url;
    await nextTick();
    linkField.value?.focus();
    linkField.value?.select();
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <div class="share-action">
    <button type="button" class="share-button" :disabled="busy" title="اشتراک‌گذاری ایستگاه" aria-label="اشتراک‌گذاری ایستگاه" @click="share">
      <AppIcon name="share" />
    </button>
    <span v-if="copied" role="status">پیوند کپی شد</span>
    <input v-if="manualUrl" ref="linkField" :value="manualUrl" readonly dir="ltr" aria-label="پیوند ایستگاه" @focus="linkField?.select()" />
  </div>
</template>

<style scoped>
.share-action { display: grid; justify-items: start; gap: 6px; font-size: .85rem; }
.share-button {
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
.share-button:hover:not(:disabled) { background: var(--active); }
.share-button:disabled { opacity: .6; cursor: default; }
.share-action input { width: min(22ch, 30vw); }
</style>
