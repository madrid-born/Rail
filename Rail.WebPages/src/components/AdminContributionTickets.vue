<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { RouterLink } from 'vue-router';
import StationNameBadge from './StationNameBadge.vue';
import { adminError, adminRequest, number } from '../services/admin';
import { useNetworkCache } from '../services/network';

interface Ticket {
  mainId: number; stationId: number; stationName: string; configurationId: number | null;
  entranceNumber: number | null; carriageNumber: number | null; doorNumber: number | null; voteCount: number;
}
const tickets = ref<Ticket[]>([]);
const loading = ref(true);
const error = ref('');
const lifetime = new AbortController();
const { snapshot } = useNetworkCache();
const stations = computed(() => new Map(snapshot.value?.data.stations.map(station => [station.id, station])));

async function load() {
  loading.value = true;
  error.value = '';
  try {
    tickets.value = await adminRequest<Ticket[]>('/api/admin/contributions/tickets',
      AbortSignal.any([lifetime.signal, AbortSignal.timeout(20_000)]));
  } catch (cause) {
    if (!lifetime.signal.aborted) error.value = adminError(cause);
  } finally { loading.value = false; }
}

function reviewLink(ticket: Ticket) {
  const query = { ticket: String(ticket.mainId) };
  return ticket.configurationId === null
    ? { name: 'admin-contribution-entrances', params: { stationId: ticket.stationId }, query }
    : { name: 'admin-contribution-platforms', params: { stationId: ticket.stationId, configurationId: ticket.configurationId }, query };
}

function ticketLabel(ticket: Ticket) {
  if (ticket.carriageNumber !== null && ticket.doorNumber !== null)
    return `سکو · واگن ${number.format(ticket.carriageNumber)}، در ${number.format(ticket.doorNumber)}`;
  return ticket.entranceNumber === null ? 'ورودی بدون شماره' : `ورودی ${number.format(ticket.entranceNumber)}`;
}

onMounted(load);
onBeforeUnmount(() => lifetime.abort());
</script>

<template>
  <p v-if="loading" role="status">در حال دریافت تیکت‌ها…</p>
  <div v-else-if="error" role="alert">
    <p>{{ error }}</p>
    <button class="text-button" type="button" @click="load">تلاش دوباره</button>
  </div>
  <p v-else-if="!tickets.length">تیکتی در انتظار بررسی نیست.</p>
  <ul v-else class="admin-list">
    <li v-for="ticket in tickets" :key="ticket.mainId">
      <RouterLink :to="reviewLink(ticket)" class="admin-row ticket-link">
        <div class="ticket-label">
          <StationNameBadge :name="ticket.stationName" :station="stations.get(String(ticket.stationId))" />
          <span>{{ ticketLabel(ticket) }}</span>
        </div>
        <small>{{ number.format(ticket.voteCount) }} رأی</small>
      </RouterLink>
    </li>
  </ul>
</template>

<style scoped>
.ticket-link { color: var(--ink); text-decoration: none; }
.ticket-label { display: grid; gap: 4px; }
.ticket-link small { flex: none; }
</style>
