<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import PageHeading from '../components/PageHeading.vue';
import { AuthError, authRequest, googleLogin, login, switchSession, useAuth } from '../services/auth';
import { reportLink } from '../services/feedback';

const route = useRoute();
const router = useRouter();
const { user } = useAuth();
const registering = computed(() => route.name === 'register');
const recovering = computed(() => route.name === 'recover');
const email = ref('');
const password = ref('');
const confirmation = ref('');
const resetCode = ref('');
const twoFactorCode = ref('');
const recoveryCode = ref(false);
const showPassword = ref(false);
const busy = ref(false);
const googleBusy = ref(false);
const needsTwoFactor = ref(false);
const error = ref('');
const notice = ref('');
const sessionIssue = ref<AuthError>();
const now = ref(Date.now());
const retryDeadline = ref(0);
let controller: AbortController | undefined;
let countdown: ReturnType<typeof setInterval> | undefined;
const title = computed(() => recovering.value ? 'بازیابی رمز عبور' : registering.value ? 'ساخت حساب' : 'ورود به حساب');
const returnTo = computed(() => {
  const path = route.query.returnTo;
  if (typeof path !== 'string' || !path.startsWith('/') || path.startsWith('//')) return;
  const destination = router.resolve(path);
  if (destination.meta.requiresSignIn || destination.name === 'saved'
    || destination.name === 'specific-station' || destination.name === 'new-trip') return destination.fullPath;
});
const authQuery = computed(() => returnTo.value ? { returnTo: returnTo.value } : {});
const factors = () => recoveryCode.value ? { twoFactorRecoveryCode: twoFactorCode.value.trim() }
  : { twoFactorCode: twoFactorCode.value.trim() || undefined };
const minutesUntilRetry = computed(() => {
  const remaining = retryDeadline.value - now.value;
  return remaining > 0 ? Math.ceil(remaining / 60_000) : 0;
});
const retryText = computed(() => new Intl.NumberFormat('fa-IR').format(minutesUntilRetry.value));

function showLoginError(cause: unknown) {
  if (cause instanceof AuthError && ['session_active', 'session_login_cooldown'].includes(cause.code ?? '')) {
    sessionIssue.value = cause;
    now.value = Date.now();
    const serverTime = Date.parse(cause.serverNow ?? '');
    const retryAt = Date.parse(cause.retryAt ?? '');
    retryDeadline.value = Number.isFinite(serverTime) ? now.value + retryAt - serverTime : retryAt;
  } else error.value = cause instanceof Error ? cause.message : 'ارتباط با سرور برقرار نشد.';
}

watch(sessionIssue, issue => {
  clearInterval(countdown);
  if (issue?.retryAt) countdown = setInterval(() => { now.value = Date.now(); }, 1000);
});

function cancelGoogle() { controller?.abort(); controller = undefined; googleBusy.value = false; }
onBeforeUnmount(() => { cancelGoogle(); clearInterval(countdown); });
watch(() => route.name, () => {
  cancelGoogle(); error.value = ''; notice.value = ''; password.value = ''; confirmation.value = '';
  needsTwoFactor.value = false; twoFactorCode.value = ''; sessionIssue.value = undefined;
});

async function submit() {
  if (busy.value || googleBusy.value) return;
  error.value = ''; notice.value = ''; sessionIssue.value = undefined;
  if (registering.value && password.value !== confirmation.value) { error.value = 'تکرار رمز عبور یکسان نیست.'; return; }
  busy.value = true;
  try {
    if (recovering.value) {
      if (resetCode.value.trim()) {
        await authRequest('reset-password', { email: email.value.trim(), resetCode: resetCode.value.trim(), newPassword: password.value });
        password.value = ''; resetCode.value = '';
        notice.value = 'رمز عبور تغییر کرد. اکنون می‌توانید وارد شوید.';
      } else {
        await authRequest('forgot-password', { email: email.value.trim() });
        notice.value = 'اگر حساب تأییدشده‌ای با این ایمیل وجود داشته باشد، کد بازیابی ارسال می‌شود.';
      }
    } else if (registering.value) {
      await authRequest('register', { email: email.value.trim(), password: password.value });
      password.value = ''; confirmation.value = '';
      notice.value = 'حساب ساخته شد. لینک تأیید ایمیل را باز کنید و سپس وارد شوید.';
    } else {
      const factor = factors();
      await login(email.value.trim(), password.value, factor.twoFactorCode, factor.twoFactorRecoveryCode);
      password.value = '';
      await router.replace(returnTo.value ?? '/settings');
    }
  } catch (cause) { showLoginError(cause); }
  finally { busy.value = false; }
}

async function resend() {
  if (!email.value.trim()) { error.value = 'ابتدا ایمیل خود را وارد کنید.'; return; }
  busy.value = true; error.value = '';
  try {
    await authRequest('resend-confirmation-email', { email: email.value.trim() });
    notice.value = 'اگر حساب به تأیید نیاز داشته باشد، لینک تأیید دوباره ارسال می‌شود.';
  } catch { error.value = 'ارسال ایمیل انجام نشد. دوباره تلاش کنید.'; }
  finally { busy.value = false; }
}

async function google() {
  error.value = ''; notice.value = ''; sessionIssue.value = undefined; googleBusy.value = true;
  controller = new AbortController();
  try {
    await googleLogin(controller.signal, factors, false, () => { needsTwoFactor.value = true; });
    await router.replace(returnTo.value ?? '/settings');
  } catch (cause) {
    if (!(cause instanceof DOMException && cause.name === 'AbortError'))
      showLoginError(cause);
  } finally { googleBusy.value = false; }
}

async function confirmSwitch() {
  const ticket = sessionIssue.value?.ticket;
  if (!ticket || busy.value || googleBusy.value) return;
  busy.value = true;
  error.value = '';
  sessionIssue.value = undefined;
  try {
    await switchSession(ticket);
    password.value = '';
    await router.replace(returnTo.value ?? '/settings');
  } catch (cause) { showLoginError(cause); }
  finally { busy.value = false; }
}
</script>

<template>
  <div class="auth-page">
    <PageHeading :title="title" description="حساب شما، همراه شما در ریل" />
    <section class="card auth-card" :aria-label="title">
      <template v-if="user && !returnTo">
        <h2>شما وارد حساب شده‌اید</h2>
        <RouterLink to="/settings" class="button">رفتن به تنظیمات</RouterLink>
      </template>
      <template v-else>
        <p v-if="route.query.sessionEnded === '1'" class="auth-notice" role="status">
          نشست شما پایان یافت. برای ادامه دوباره وارد شوید.
        </p>
        <p v-if="returnTo && !registering && !recovering" class="auth-notice" role="status">
          برای استفاده از این قابلیت، باید وارد حساب کاربری خود شوید.
        </p>
        <form @submit.prevent="submit">
          <fieldset :disabled="busy || googleBusy">
            <label for="account-email">ایمیل</label>
            <input id="account-email" v-model="email" type="email" inputmode="email" autocomplete="username" dir="ltr" required maxlength="254" placeholder="you@example.com">
            <template v-if="recovering">
              <p class="field-help">ابتدا کد بازیابی را درخواست کنید. سپس کد دریافتی و رمز جدید را وارد کنید.</p>
              <label for="reset-code">کد بازیابی ایمیل‌شده (پس از دریافت)</label>
              <input id="reset-code" v-model="resetCode" autocomplete="one-time-code" dir="ltr">
            </template>
            <template v-if="!recovering || resetCode.trim()">
              <label for="account-password">{{ recovering ? 'رمز عبور جدید' : 'رمز عبور' }}</label>
              <div class="password-field">
                <input id="account-password" v-model="password" :type="showPassword ? 'text' : 'password'"
                  :autocomplete="registering || recovering ? 'new-password' : 'current-password'" dir="ltr" required
                  :minlength="registering || recovering ? 6 : undefined" :aria-describedby="registering || recovering ? 'password-help' : undefined">
                <button type="button" class="text-button" :aria-pressed="showPassword" @click="showPassword = !showPassword">{{ showPassword ? 'پنهان' : 'نمایش' }}</button>
              </div>
              <p v-if="registering || recovering" id="password-help" class="field-help">حداقل ۶ نویسه، شامل حرف بزرگ و کوچک انگلیسی، عدد و نشانه</p>
            </template>
            <template v-if="registering">
              <label for="confirm-password">تکرار رمز عبور</label>
              <input id="confirm-password" v-model="confirmation" :type="showPassword ? 'text' : 'password'" autocomplete="new-password" dir="ltr" required>
            </template>
            <button class="button auth-submit" type="submit">{{ busy ? 'در حال انجام…' : recovering ? (resetCode.trim() ? 'ثبت رمز جدید' : 'ارسال کد بازیابی') : registering ? 'ساخت حساب' : 'ورود' }}</button>
          </fieldset>
        </form>
        <template v-if="(!registering && !recovering) || needsTwoFactor">
          <details class="two-factor" :open="needsTwoFactor">
            <summary>کد تأیید دو مرحله‌ای (در صورت فعال بودن)</summary>
            <label for="two-factor-code">{{ recoveryCode ? 'کد بازیابی' : 'کد برنامهٔ تأیید هویت' }}</label>
            <input id="two-factor-code" v-model="twoFactorCode" autocomplete="one-time-code" dir="ltr" :disabled="busy">
            <label class="checkbox-label"><input v-model="recoveryCode" type="checkbox">استفاده از کد بازیابی</label>
            <p v-if="needsTwoFactor" role="status">کد را وارد کنید؛ ورود با گوگل خودکار ادامه می‌یابد.</p>
          </details>
          <RouterLink v-if="!registering && !recovering" :to="{ name: 'recover', query: authQuery }" class="auth-link">رمز عبور را فراموش کرده‌اید؟</RouterLink>
        </template>
        <p v-if="error" class="auth-error" role="alert">{{ error }}</p>
        <p v-if="notice" class="auth-notice" role="status">{{ notice }}</p>
        <div v-if="sessionIssue" class="auth-notice" role="status">
          <p>{{ sessionIssue.message }}</p>
          <p v-if="minutesUntilRetry">{{ retryText }} دقیقه تا امکان ورود باقی مانده است.</p>
          <p v-else-if="!sessionIssue.ticket">اکنون می‌توانید دوباره برای ورود تلاش کنید.</p>
          <button v-if="sessionIssue.code === 'session_active'" class="button" type="button"
            :disabled="!sessionIssue.ticket || minutesUntilRetry > 0 || busy || googleBusy" @click="confirmSwitch">
            پایان دادن به نشست قبلی و ورود
          </button>
        </div>
        <template v-if="!recovering">
          <div class="auth-divider"><span>یا</span></div>
          <button class="button google-button" type="button" :disabled="busy || googleBusy" @click="google">
            <span class="google-mark" aria-hidden="true">G</span>{{ googleBusy ? 'منتظر تکمیل ورود با گوگل…' : 'ادامه با گوگل' }}
          </button>
          <button v-if="googleBusy" class="text-button" type="button" @click="cancelGoogle">لغو ورود با گوگل</button>
          <p v-if="googleBusy" role="status" class="field-help">ورود را در مرورگر تکمیل کنید و به Rail برگردید.</p>
          <button class="text-button" type="button" :disabled="busy || googleBusy" @click="resend">ارسال دوبارهٔ ایمیل تأیید</button>
        </template>
        <p class="auth-switch">
          {{ registering ? 'حساب دارید؟' : recovering ? 'رمز عبور را به یاد آوردید؟' : 'حساب ندارید؟' }}
          <RouterLink :to="{ name: registering || recovering ? 'login' : 'register', query: authQuery }">{{ registering || recovering ? 'ورود' : 'ساخت حساب' }}</RouterLink>
        </p>
        <RouterLink class="auth-link" :to="reportLink('bug', 'account', title)">گزارش مشکل حساب و ورود</RouterLink>
      </template>
    </section>
  </div>
</template>
