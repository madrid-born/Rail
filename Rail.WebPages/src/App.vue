<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, provide, ref, shallowRef, watch } from 'vue';
import { RouterView, useRoute, useRouter } from 'vue-router';
import { installAppChrome } from './services/appChrome';
import { listenForSharedStations } from './services/stationLinks';
import AppHeader from './components/AppHeader.vue';
import BottomNavigation from './components/BottomNavigation.vue';
import StaleDataDialog from './components/StaleDataDialog.vue';
import MapPreferencesDialog from './components/MapPreferencesDialog.vue';
import AppNoticeDialog from './components/AppNoticeDialog.vue';
import { checkNetworkCache, useNetworkCache } from './services/network';
import { initializeTimetableCache, onTimetableVisibilityChange } from './services/timetable';
import { checkActiveSession, initializeAuth, resumeAuth, useAuth } from './services/auth';
import { pageHeadingKey } from './composables/pageHeading';
import { useAppNotices } from './composables/useAppNotices';
import type { PageHeadingState } from './composables/pageHeading';

const route = useRoute();
const router = useRouter();
let removeAppChrome: (() => void) | undefined;
let stopListeningForStations: (() => void) | undefined;
const pageHeading = shallowRef<PageHeadingState>();
provide(pageHeadingKey, pageHeading);
const content = ref<HTMLElement>();
const { staleWarning, dismissWarning } = useNetworkCache();
const { notice, markShown, dismiss, openLink } = useAppNotices();
let authTimer: ReturnType<typeof setInterval> | undefined;
let profileTimer: ReturnType<typeof setInterval> | undefined;
const { sessionEnded } = useAuth();

function onVisibilityChange() {
  if (document.visibilityState === 'visible') void checkActiveSession();
  if (route.name === 'specific-station') return;
  onTimetableVisibilityChange();
  if (document.visibilityState === 'visible') void checkNetworkCache();
  if (document.visibilityState === 'visible') void resumeAuth();
}

onMounted(() => {
  removeAppChrome = installAppChrome(router);
  stopListeningForStations = listenForSharedStations(router);
  initializeForRoute();
  authTimer = setInterval(() => {
    if (document.visibilityState === 'visible') void checkActiveSession();
  }, 15_000);
  profileTimer = setInterval(() => {
    if (document.visibilityState === 'visible' && route.name !== 'specific-station') void resumeAuth();
  }, 10 * 60_000);
  document.addEventListener('visibilitychange', onVisibilityChange);
});
function initializeForRoute() {
  // Station details bootstrap themselves with one aggregate response, including
  // cold deep links. Defer unrelated network, timetable and account requests.
  if (route.name === 'specific-station') return;
  void initializeAuth();
  void checkNetworkCache();
  initializeTimetableCache();
}
watch(() => route.name, initializeForRoute);
watch(sessionEnded, () => {
  void router.replace({ name: 'login', query: {
    sessionEnded: '1', returnTo: route.meta.requiresSignIn ? route.fullPath : undefined,
  } });
});
onBeforeUnmount(() => {
  removeAppChrome?.();
  stopListeningForStations?.();
  document.removeEventListener('visibilitychange', onVisibilityChange);
  clearInterval(authTimer);
  clearInterval(profileTimer);
});

watch(() => route.fullPath, async () => {
  await nextTick();
  content.value?.focus({ preventScroll: true });
});
</script>

<template>
  <AppHeader :key="route.name === 'map' ? 'map' : 'pages'" :fixed="route.name === 'map'"
    :page-title="pageHeading?.title ?? String(route.meta.title ?? '')" :page-color="pageHeading?.color" />
  <main ref="content" tabindex="-1"
    :class="{ 'map-page-shell': route.name === 'map', 'station-page-shell': route.name === 'specific-station', 'saved-page-shell': route.name === 'saved' }">
    <RouterView />
  </main>
  <BottomNavigation />
  <StaleDataDialog v-if="!notice" :open="staleWarning" @dismiss="dismissWarning" />
  <MapPreferencesDialog />
  <AppNoticeDialog v-if="notice && route.name !== 'feedback' && route.name !== 'feedback-history'"
    :key="notice.id" :notice="notice" :open-link="openLink"
    @shown="markShown" @dismiss="dismiss" />
</template>

<style scoped>
main.map-page-shell { position: fixed; inset: var(--map-header-offset) 0 0; width: 100%; margin: 0; padding: 0; overflow: hidden; }
main.station-page-shell { width: 100%; padding-inline: clamp(8px, 1.2vw, 16px); font-size: .9375rem; }
main.saved-page-shell {
  display: flex;
  flex-direction: column;
  height: calc(100dvh - 54px - env(safe-area-inset-top, 0px));
  min-height: 450px;
}
</style>
