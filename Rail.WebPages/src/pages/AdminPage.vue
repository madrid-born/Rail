<script setup lang="ts">
import { watch } from 'vue';
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import '../components/adminPanel.css';
import { useAuth } from '../services/auth';

const router = useRouter();
const route = useRoute();
const { isAdmin, user } = useAuth();
const tools = ['admin-feedback', 'admin-notices', 'admin-push', 'admin-metro-data', 'admin-contributions']
  .map(name => ({ name, title: router.resolve({ name }).meta.title }));
watch(isAdmin, allowed => {
  if (!allowed) void router.replace({ name: 'settings' });
}, { immediate: true });
</script>

<template>
  <template v-if="isAdmin">
    <PageHeading :title="String(route.meta.title)" />
    <nav v-if="route.name === 'admin'" class="admin-menu" aria-label="ابزارهای مدیریت" dir="rtl">
      <RouterLink v-for="tool in tools" :key="tool.name" :to="{ name: tool.name }" class="card admin-menu-link">
        <strong>{{ tool.title }}</strong>
        <span aria-hidden="true">‹</span>
      </RouterLink>
    </nav>
    <section v-else :key="user?.id" class="card admin-panel admin-stack" :aria-label="String(route.meta.title)" dir="rtl">
      <RouterView />
    </section>
  </template>
</template>

<style scoped>
.admin-menu { display: grid; gap: 12px; }
.admin-menu-link { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 14px 18px; text-decoration: none; }
.admin-menu-link:hover { border-color: var(--teal); }
.admin-menu-link span { color: var(--teal); font-size: 22px; line-height: 1; }
</style>
