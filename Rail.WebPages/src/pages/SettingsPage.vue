<script setup lang="ts">
import AccountProfile from '../components/AccountProfile.vue';
import AppIcon from '../components/AppIcon.vue';
import PageHeading from '../components/PageHeading.vue';
import { useTheme } from '../composables/useTheme';
import { computed, ref } from 'vue';
import { RouterLink } from 'vue-router';
import { useAuth } from '../services/auth';
import { useMapPreferences } from '../services/mapPreferences';
import { checkNetworkCache, useNetworkCache } from '../services/network';

const { theme } = useTheme();
const { show: showMapPreferences } = useMapPreferences();
const { loading: networkLoading, snapshot: networkSnapshot } = useNetworkCache();
const lastNetworkUpdate = computed(() => networkSnapshot.value
  ? new Intl.DateTimeFormat('fa-IR', {
      timeZone: 'Asia/Tehran', dateStyle: 'medium', timeStyle: 'short', hourCycle: 'h23',
    }).format(new Date(networkSnapshot.value.savedAtUtc))
  : undefined);
const networkMessage = ref('');
async function refreshNetwork() {
  networkMessage.value = '';
  const success = await checkNetworkCache(true);
  networkMessage.value = success ? 'اطلاعات ایستگاه‌ها و مسیرها به‌روز شد.'
    : 'دریافت اطلاعات تازه انجام نشد. اطلاعات ذخیره‌شده حفظ شد.';
}
const { user, ready } = useAuth();
</script>

<template>
  <PageHeading title="تنظیمات" description="حساب کاربری و ظاهر برنامه را مدیریت کنید." />
  <section class="card account-card" aria-labelledby="account-title">
    <div class="account-heading">
      <h2 id="account-title">حساب کاربری</h2>
      <RouterLink :to="{ name: 'account-edit' }" class="account-edit-link"
        aria-label="ویرایش حساب شخصی" title="ویرایش حساب شخصی">
        <AppIcon name="settings" />
      </RouterLink>
    </div>
    <p v-if="!ready" role="status">در حال بررسی حساب…</p>
    <RouterLink v-else-if="user" :to="{ name: 'account-edit' }" class="account-profile-link" title="ویرایش حساب شخصی">
      <AccountProfile :user="user" class="account-summary" />
    </RouterLink>
    <RouterLink v-else :to="{ name: 'login' }" class="button">ورود / ساخت حساب</RouterLink>
  </section>
  <section class="card contribution-card" aria-labelledby="feedback-title">
    <h2 id="feedback-title">گزارش مشکل و پیشنهاد</h2>
    <RouterLink class="button" :to="{ name: 'feedback' }">ارسال گزارش</RouterLink>
    <RouterLink class="button" :to="{ name: 'feedback-history' }">پیگیری گزارش‌ها</RouterLink>
  </section>
  <section class="card contribution-card" aria-labelledby="contribute-title">
    <h2 id="contribute-title">جمع آوری داده</h2>
    <RouterLink class="button" :to="{ name: 'contribution-stations' }">انتخاب ایستگاه</RouterLink>
  </section>
  <section class="card" aria-labelledby="appearance-title">
    <h2 id="appearance-title">تنظیمات برنامه</h2>
    <div class="setting-row">
      <div><label for="theme">ظاهر برنامه</label><p>روشن، تیره یا هماهنگ با دستگاه</p></div>
      <select id="theme" v-model="theme">
        <option value="system">مطابق دستگاه</option>
        <option value="light">روشن</option>
        <option value="dark">تیره</option>
      </select>
    </div>
    <div class="setting-row">
      <div><strong>نقشه</strong><p>خطوط و نمایش نام ایستگاه‌ها</p></div>
      <button type="button" class="text-button" aria-haspopup="dialog" @click="showMapPreferences">تنظیمات نقشه</button>
    </div>
    <div class="setting-row">
      <div><strong>زبان برنامه</strong><p>فارسی</p></div>
      <span lang="en" class="version">Rail</span>
    </div>
    <div class="setting-row">
      <div>
        <strong>اطلاعات ایستگاه‌ها و مسیرها</strong>
        <p>دریافت آخرین تغییرات، پیش از به‌روزرسانی خودکار ۲۴ ساعته</p>
        <p v-if="lastNetworkUpdate">آخرین به‌روزرسانی:
          <time :datetime="networkSnapshot?.savedAtUtc">{{ lastNetworkUpdate }}</time>
          <span> (به وقت تهران)</span>
        </p>
        <p v-else>اطلاعات هنوز دریافت نشده است.</p>
      </div>
      <button type="button" class="text-button" :disabled="networkLoading" @click="refreshNetwork">
        {{ networkLoading ? 'در حال دریافت…' : 'به‌روزرسانی اطلاعات' }}
      </button>
    </div>
    <p v-if="networkMessage" role="status">{{ networkMessage }}</p>
  </section>
</template>

<style scoped>
.contribution-card { margin-block-end: 20px; }
.contribution-card .button { width: 100%; }
.account-heading { display: flex; align-items: center; justify-content: space-between; gap: 10px; }
.account-heading h2 { margin: 0; }
.account-profile-link { display: block; border-radius: 12px; text-decoration: none; }
.account-summary { margin-block-end: 0; }
.account-edit-link {
  display: grid;
  place-items: center;
  flex: none;
  width: 44px;
  height: 44px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--canvas);
  color: var(--teal);
}
.account-edit-link:hover { background: var(--active); }
.account-edit-link svg { width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.7; }
</style>
