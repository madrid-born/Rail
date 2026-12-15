<script setup lang="ts">
import { computed } from 'vue';
import { RouterLink } from 'vue-router';
import AppIcon from './AppIcon.vue';
import { reportLink } from '../services/feedback';
import type { FeedbackContext, InformationArea } from '../services/feedback';

const props = defineProps<{ area: InformationArea; screen: string; context?: FeedbackContext; tripLink?: string; label?: string }>();
const target = computed(() => {
  const link = reportLink('information', props.area, props.screen, props.context);
  return { ...link, query: { ...link.query, quick: '1' },
    state: props.tripLink ? { feedbackTripLink: props.tripLink } : undefined };
});
</script>

<template>
  <RouterLink class="report-flag" :aria-label="label ?? 'گزارش اطلاعات نادرست'" :title="label ?? 'گزارش اطلاعات نادرست'"
    :to="target" @click.stop>
    <AppIcon name="flag" />
  </RouterLink>
</template>

<style scoped>
.report-flag {
  display: inline-grid; place-items: center; flex: none; inline-size: 44px; block-size: 44px;
  border: 1px solid var(--border); border-radius: 12px; background: var(--surface);
  color: var(--teal); text-decoration: none; vertical-align: middle;
}
.report-flag:hover, .report-flag:focus-visible { background: var(--active); }
.report-flag svg { width: 20px; height: 20px; fill: none; stroke: currentColor; stroke-width: 1.7; stroke-linecap: round; stroke-linejoin: round; }
</style>
