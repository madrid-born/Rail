<script setup lang="ts">
import { ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import AdminNotices from '../components/AdminNotices.vue';
import AdminPushNotifications from '../components/AdminPushNotifications.vue';
import AdminRailData from '../components/AdminRailData.vue';
import PageHeading from '../components/PageHeading.vue';
import '../components/adminPanel.css';
import { useAuth } from '../services/auth';

const router = useRouter();
const { isAdmin, user } = useAuth();
const tab = ref<'notices' | 'push' | 'data'>('notices');
watch(isAdmin, allowed => {
  if (!allowed) void router.replace({ name: 'settings' });
}, { immediate: true });
</script>

<template>
  <template v-if="isAdmin">
    <PageHeading title="پنل ادمین" description="اطلاعیه‌ها، اعلان‌های پوش و داده‌های شبکهٔ مترو را مدیریت کنید." />
    <section :key="user?.id" class="card admin-panel admin-stack" aria-label="ابزارهای مدیریت" dir="rtl">
      <div class="admin-tabs" role="group" aria-label="بخش‌های پنل ادمین">
        <button type="button" :aria-pressed="tab === 'notices'" @click="tab = 'notices'">مدیریت اطلاعیه‌ها</button>
        <button type="button" :aria-pressed="tab === 'push'" @click="tab = 'push'">اعلان پوش</button>
        <button type="button" :aria-pressed="tab === 'data'" @click="tab = 'data'">داده‌های مترو</button>
      </div>
      <AdminNotices v-if="tab === 'notices'" />
      <AdminPushNotifications v-else-if="tab === 'push'" />
      <AdminRailData v-else />
    </section>
  </template>
</template>
