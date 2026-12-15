<script setup lang="ts">
import { computed } from 'vue';
import EmptyState from '../components/EmptyState.vue';
import PageHeading from '../components/PageHeading.vue';
import RouteTodayTrains from '../components/RouteTodayTrains.vue';
import { checkNetworkCache, useNetworkCache } from '../services/network';
import { stationDirectory } from '../services/stationDirectory';
import { tehranDate } from '../services/routeSchedule';
import ReportFlag from '../components/ReportFlag.vue';

const props = defineProps<{ routeId: string }>();
const { snapshot, failed } = useNetworkCache();
const network = computed(() => snapshot.value?.data);
const stations = computed(() => new Map(network.value?.stations.map(station => [station.id, station])));
const route = computed(() => network.value?.routes.find(item => item.id === props.routeId));
const line = computed(() => network.value?.lines.find(item => item.id === route.value?.lineId));
const workingStops = computed(() => {
  const data = network.value;
  const selected = route.value;
  if (!data || !selected) return [];
  const operating = stationDirectory(data, false).routes.find(item => item.id === selected.id);
  return [...(operating?.stops ?? [])].sort((a, b) => a.sequence - b.sequence);
});
const available = computed(() => new Set(workingStops.value.map(stop => stop.stationId)).size >= 2);
const lineColor = computed(() => /^#[\da-f]{6}$/i.test(line.value?.color ?? '') ? line.value!.color : 'var(--teal)');
const description = computed(() => {
  if (!available.value) return line.value?.nameFa ?? '';
  return `${line.value?.nameFa} · از ${workingStops.value[0]?.nameFa} تا ${workingStops.value.at(-1)?.nameFa}`;
});
</script>

<template>
  <PageHeading title="قطارهای امروز" :description="description">
    <template #actions>
      <ReportFlag area="timetable" screen="قطارهای امروز" :context="{
        routeId: props.routeId, line: line?.nameFa, lineId: line?.id.toString(), dateTime: tehranDate(Date.now()),
      }" label="گزارش مشکل زمان‌بندی" />
    </template>
  </PageHeading>
  <EmptyState v-if="failed && !network" icon="stations" title="اطلاعات دریافت نشد" description="اتصال اینترنت را بررسی کنید و دوباره تلاش کنید.">
    <button class="button" type="button" @click="checkNetworkCache()">تلاش دوباره</button>
  </EmptyState>
  <p v-else-if="!network" class="card loading" role="status">در حال دریافت اطلاعات مسیر…</p>
  <EmptyState v-else-if="!route || !available" icon="stations" title="مسیر در دسترس نیست" description="از فهرست ایستگاه‌ها یک مسیر فعال را انتخاب کنید." />
  <section v-else :style="{ '--line-color': lineColor }" aria-label="برنامهٔ حرکت">
    <RouteTodayTrains :key="route.id" :route="route" :stations="stations" :working-stops="workingStops" />
  </section>
</template>

<style scoped>
.loading { padding: 16px; }
</style>
