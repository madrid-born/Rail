<script setup lang="ts">
import { computed } from 'vue';
import { feedbackAreaLabel, feedbackDate, feedbackFieldLabel, feedbackKinds } from '../services/feedback';
import type { FeedbackDetails } from '../services/feedback';
import { parseFeedbackTripLink } from '../services/feedbackTrip';

const props = defineProps<{ report: FeedbackDetails; showTripLink?: boolean }>();
const context = computed(() => Object.entries(props.report.context).filter(([key]) => key !== 'tripReplay'));
const tripLink = computed(() => props.showTripLink && props.report.kind === 'information' && props.report.area === 'trip'
  ? parseFeedbackTripLink(props.report.context.tripReplay) : undefined);
</script>

<template>
  <div class="report-details">
    <h2>{{ feedbackKinds[report.kind] }}<template v-if="report.area"> · {{ feedbackAreaLabel(report.kind, report.area) }}</template></h2>
    <p>
      <time :datetime="report.createdAtUtc">{{ feedbackDate.format(new Date(report.createdAtUtc)) }}</time>
      · {{ report.readAtUtc ? 'خوانده‌شده' : 'در انتظار بررسی' }}
    </p>
    <p class="report-description" dir="auto">{{ report.description }}</p>
    <dl v-if="context.length" class="report-context">
      <div v-for="[key, value] in context" :key="key">
        <dt>{{ feedbackFieldLabel(key) }}</dt><dd><bdi>{{ value }}</bdi></dd>
      </div>
    </dl>
    <RouterLink v-if="tripLink" class="button replay-trip" :to="tripLink">اجرای دوبارهٔ سفر</RouterLink>
  </div>
</template>

<style scoped>
.report-details { display: grid; gap: 10px; }
.report-details :is(h2, p, dl, dd) { margin: 0; }
.report-description { white-space: pre-wrap; overflow-wrap: anywhere; }
.report-context { display: grid; gap: 8px; grid-template-columns: repeat(auto-fit, minmax(min(100%, 160px), 1fr)); }
.report-context dt { color: var(--muted); }
.report-context dd { overflow-wrap: anywhere; }
.replay-trip { justify-self: start; }
</style>
