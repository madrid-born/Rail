<script setup lang="ts">
import { onBeforeUnmount, ref, shallowRef } from 'vue';
import { RouterLink } from 'vue-router';
import AccountProfile from '../components/AccountProfile.vue';
import PageHeading from '../components/PageHeading.vue';
import { googleLogin, useAuth } from '../services/auth';

const { user, ready, isAdmin, logout } = useAuth();
const busy = ref(false);
const message = ref('');
const controller = shallowRef<AbortController>();
onBeforeUnmount(() => controller.value?.abort());

async function signOut() {
  busy.value = true;
  message.value = '';
  try { await logout(); }
  catch { message.value = 'حذف نشست ذخیره‌شده انجام نشد. دوباره تلاش کنید.'; }
  finally { busy.value = false; }
}

async function linkGoogle() {
  busy.value = true;
  message.value = '';
  controller.value = new AbortController();
  try { await googleLogin(controller.value.signal, () => ({}), true); }
  catch (cause) {
    if (!(cause instanceof DOMException && cause.name === 'AbortError'))
      message.value = cause instanceof Error ? cause.message : 'اتصال حساب انجام نشد.';
  } finally {
    controller.value = undefined;
    busy.value = false;
  }
}
</script>

<template>
  <PageHeading title="ویرایش حساب شخصی" description="حساب و روش ورود خود را مدیریت کنید." />
  <div class="account-page">
    <section class="card" aria-labelledby="account-title">
      <h2 id="account-title">حساب کاربری</h2>
      <p v-if="!ready" role="status">در حال بررسی حساب…</p>
      <AccountProfile v-else-if="user" :user="user" class="profile" />
      <template v-else>
        <p>برای دسترسی به حساب خود وارد شوید یا حساب بسازید.</p>
        <RouterLink :to="{ name: 'login' }" class="button">ورود / ساخت حساب</RouterLink>
      </template>
    </section>
    <template v-if="ready && user">
      <RouterLink v-if="isAdmin" :to="{ name: 'admin' }" class="card admin-link">پنل ادمین</RouterLink>
      <div v-if="user.googleLinked === false || controller" class="account-actions">
        <button v-if="user.googleLinked === false" class="button google-button" :disabled="busy" @click="linkGoogle">اتصال حساب گوگل</button>
        <button v-if="controller" class="text-button" @click="controller.abort()">لغو اتصال</button>
      </div>
    </template>
    <p v-if="message" role="status">{{ message }}</p>
    <button v-if="ready && user" type="button" class="sign-out" :disabled="busy" @click="signOut">
      خروج از حساب کاربری
    </button>
  </div>
</template>

<style scoped>
.account-page { display: grid; gap: 16px; }
.profile { margin-block-end: 0; }
.admin-link, .sign-out { padding: 14px 20px; font-weight: 700; }
.admin-link { text-decoration: none; color: var(--teal); }
.admin-link:hover { background: var(--active); }
.sign-out {
  min-height: 52px;
  border: 1px solid transparent;
  border-radius: 16px;
  background: #b42318;
  color: #fff;
  text-align: start;
}
.sign-out:enabled:hover { background: #941e16; }
</style>
