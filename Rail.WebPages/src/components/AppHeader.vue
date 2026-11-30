<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import { pages } from '../navigation';
import { restoreTripPinsOnBack } from '../services/mapNavigation';
import { hasPreviousAppPage } from '../services/pageViewState';
import appLogo from '../assets/rail-app-icon.svg';
defineProps<{ pageTitle: string; pageColor?: string; fixed?: boolean }>();
const route = useRoute();
const router = useRouter();
const showBack = computed(() => route.name != null && !pages.some(page => page.name === route.name));
const suppressBackHover = ref(false);
function goBack() {
  suppressBackHover.value = true;
  if (route.name === 'new-trip') restoreTripPinsOnBack();
  if (hasPreviousAppPage(router.options.history.state.back)) router.back();
  else void router.replace({ name: route.meta.backFallback ?? 'map' });
}
const header = ref<HTMLElement>();
const scrolledPast = ref(false);
let observer: IntersectionObserver | undefined;
onMounted(() => {
  observer = new IntersectionObserver(([entry]) => {
    if (entry) scrolledPast.value = !entry.isIntersecting && entry.boundingClientRect.bottom <= 0;
  });
  if (header.value) observer.observe(header.value);
});
onBeforeUnmount(() => observer?.disconnect());
</script>

<template>
  <header v-if="!fixed" ref="header" class="app-header" :inert="scrolledPast" :aria-hidden="scrolledPast">
    <RouterLink class="brand" to="/map" aria-label="Rail، نقشه">
      <img class="brand-logo" :src="appLogo" alt="" width="42" height="42" />Rail
    </RouterLink>
    <button v-if="showBack" type="button" class="header-back" :class="{ 'suppress-hover': suppressBackHover }"
      aria-label="بازگشت" title="بازگشت" @pointermove="suppressBackHover = false" @click="goBack">
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12h14m-7-7 7 7-7 7" /></svg>
    </button>
  </header>
  <Transition name="compact-header">
    <header v-if="fixed || scrolledPast" class="compact-header" :class="{ 'map-header': fixed }" aria-label="عنوان صفحه">
      <div class="compact-inner">
        <RouterLink class="brand" to="/map" aria-label="Rail، نقشه">
          <img class="brand-logo" :src="appLogo" alt="" width="32" height="32" />Rail
        </RouterLink>
        <strong class="compact-title" dir="rtl" :title="pageTitle">
          <span v-if="route.name === 'specific-station'" class="station-title" :style="{ '--station-color': pageColor ?? 'var(--teal)' }">{{ pageTitle }}</span>
          <template v-else>{{ pageTitle }}</template>
        </strong>
        <button v-if="showBack" type="button" class="header-back" :class="{ 'suppress-hover': suppressBackHover }"
          aria-label="بازگشت" title="بازگشت" @pointermove="suppressBackHover = false" @click="goBack">
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 12h14m-7-7 7 7-7 7" /></svg>
        </button>
      </div>
    </header>
  </Transition>
</template>

<style scoped>
.app-header { direction: ltr; justify-content: flex-start; }
.app-header .brand { line-height: 1.5; }
.brand-logo { display: block; flex: none; }
.header-back { margin-left: auto; display: grid; place-items: center; width: 44px; height: 44px; border: 0; background: transparent; border-radius: 12px; color: var(--ink); }
.header-back:active { background: var(--active); }
@media (hover: hover) and (pointer: fine) {
  .header-back:not(.suppress-hover):hover { background: var(--active); }
}
.compact-header { position: fixed; top: 0; inset-inline: 0; z-index: 20; background: var(--canvas); border-bottom: 1px solid var(--border); box-shadow: 0 4px 20px #00000012; }
.compact-inner { direction: ltr; display: flex; align-items: center; gap: 14px; width: min(100%, 1120px); margin-inline: auto; padding: env(safe-area-inset-top, 0px) 32px 0; min-height: calc(var(--compact-header-height) + env(safe-area-inset-top, 0px)); }
.compact-header .brand { font-size: 22px; gap: 8px; flex: none; }
.compact-title { min-width: 0; flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; text-align: right; font-size: 16px; }
.station-title { display: inline-block; max-width: 100%; padding: 4px 12px; border: 2px solid var(--station-color); border-radius: 10px; color: var(--ink); vertical-align: middle; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.compact-header .header-back { margin-left: 0; flex: none; }
.compact-header-enter-active, .compact-header-leave-active { transition: opacity .15s ease, transform .15s ease; }
.compact-header-enter-from, .compact-header-leave-to { opacity: 0; transform: translateY(-8px); }
@media (max-width: 600px) { .compact-inner { padding-inline: 20px; gap: 10px; } }
@media (prefers-reduced-motion: reduce) { .compact-header-enter-active, .compact-header-leave-active { transition: none; } }
</style>
