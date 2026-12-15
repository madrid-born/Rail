<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { RouterLink } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import ReportFlag from '../components/ReportFlag.vue';
import EmptyState from '../components/EmptyState.vue';
import StationNameBadge from '../components/StationNameBadge.vue';
import { useAuth } from '../services/auth';
import { FavoriteType, listFavorites, type Favorite } from '../services/favorites';
import { useNetworkCache } from '../services/network';

const { user, ready } = useAuth();
const { snapshot } = useNetworkCache();
const items = ref<Favorite[]>([]);
const loading = ref(false);
const loadFailed = ref(false);
const retry = ref(0);

watch([() => user.value?.id, retry], async ([userId], _, cleanup) => {
  items.value = [];
  loadFailed.value = false;
  loading.value = Boolean(userId);
  if (!userId) return;
  const controller = new AbortController();
  cleanup(() => controller.abort());
  try {
    const favorites = await listFavorites(controller.signal);
    if (!controller.signal.aborted) items.value = favorites;
  } catch {
    if (!controller.signal.aborted) loadFailed.value = true;
  } finally {
    if (!controller.signal.aborted) loading.value = false;
  }
}, { immediate: true });

const stationById = computed(() => new Map(snapshot.value?.data.stations.map(station => [station.id, station])));
const stations = computed(() => items.value.filter(item => item.favoriteType === FavoriteType.Station));
const trips = computed(() => items.value.filter(item => item.favoriteType === FavoriteType.Navigation));
</script>

<template>
  <PageHeading title="ذخیره‌شده‌ها" description="جای ایستگاه‌ها و سفرهای مورد علاقهٔ شما">
    <template v-if="ready && user" #actions>
      <ReportFlag area="other" screen="ذخیره‌شده‌ها" label="گزارش اطلاعات نادرست ذخیره‌شده‌ها" />
    </template>
  </PageHeading>
  <p v-if="!ready || loading" class="card" role="status">در حال دریافت ذخیره‌شده‌ها…</p>
  <EmptyState v-else-if="!user" icon="saved" title="وارد حساب شوید" description="برای ذخیره و مشاهدهٔ ایستگاه‌ها و مسیرهای خود وارد حساب شوید.">
    <RouterLink class="button" :to="{ name: 'login', query: { returnTo: '/saved' } }">ورود به حساب</RouterLink>
  </EmptyState>
  <EmptyState v-else-if="loadFailed" icon="saved" title="ذخیره‌شده‌ها دریافت نشد" description="اتصال اینترنت را بررسی کنید و دوباره تلاش کنید.">
    <button class="button" type="button" @click="retry++">تلاش دوباره</button>
  </EmptyState>
  <div v-else class="saved-sections">
    <details class="saved-section" open>
      <summary>ایستگاه‌ها</summary>
      <ul v-if="stations.length" class="saved-list">
        <li v-for="station in stations" :key="station.id">
          <RouterLink class="card saved-item" :to="{ name: 'specific-station', params: { stationId: station.itemId } }">
            <StationNameBadge :name="station.stationNameFa || `ایستگاه ${station.itemId}`"
              :station="stationById.get(String(station.itemId))" />
          </RouterLink>
        </li>
      </ul>
      <p v-else class="saved-empty">هنوز ایستگاهی ذخیره نشده است.</p>
    </details>
    <details class="saved-section" open>
      <summary>سفرها</summary>
      <ul v-if="trips.length" class="saved-list">
        <li v-for="trip in trips" :key="trip.id">
          <RouterLink class="card saved-item trip-title" :to="`/trip/new?${trip.detailedJson}`">
            <bdi>{{ trip.title || 'سفر بدون عنوان' }}</bdi>
          </RouterLink>
        </li>
      </ul>
      <p v-else class="saved-empty">هنوز سفری ذخیره نشده است.</p>
    </details>
  </div>
</template>

<style scoped>
.saved-sections { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 12px; }
.saved-section[open] { min-height: 64px; overflow: auto; }
.saved-sections:has(> .saved-section[open] + .saved-section[open]) > .saved-section[open] { flex: 1 1 0; }
.saved-section summary {
  position: sticky;
  inset-block-start: 0;
  z-index: 1;
  padding: 8px 4px;
  background: var(--canvas);
  font-size: 20px;
  font-weight: 700;
  cursor: pointer;
}
.saved-section summary:focus-visible { outline-offset: -4px; }
.saved-list { display: grid; gap: 8px; list-style: none; margin: 0; padding: 4px 2px 8px; }
.saved-item.card {
  display: flex;
  align-items: center;
  min-height: 52px;
  padding: 8px 14px;
  border-radius: 16px;
  text-decoration: none;
  overflow-wrap: anywhere;
}
.saved-item.card:hover, .saved-item.card:focus-visible { background: var(--active); }
.saved-item:focus-visible { outline-offset: -3px; }
.trip-title { font-weight: 700; }
.saved-empty { padding: 8px 4px; }
</style>
