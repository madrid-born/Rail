import { readonly, ref } from 'vue';
import { apiBase } from './api';
import { installationPublicKey, signInstallationTicket } from './installation';

export interface Account { id: string; userName: string; email: string; displayName?: string; roles?: string[]; googleLinked?: boolean }
interface Tokens { accessToken: string; refreshToken: string; expiresIn: number }
interface Session { refreshToken: string; user: Account | null }
interface NativeBridge { InvokeDotNet(method: string, args?: unknown[]): Promise<unknown> }
declare global { interface Window { HybridWebView?: NativeBridge } }

const storageKey = 'rail.auth.session.v1';
const user = ref<Account | null>(null);
const ready = ref(false);
const isAdmin = ref(false);
const sessionEnded = ref(0);
let session: Session | null = null;
let accessToken = '';
let expiresAt = 0;
let generation = 0;
let initialization: Promise<void> | undefined;
let refreshing: Promise<void> | undefined;
let checkingSession: Promise<void> | undefined;

export class AuthError extends Error {
  constructor(public status: number, public code?: string, message = 'ارتباط با سرور برقرار نشد. دوباره تلاش کنید.',
    public retryAt?: string, public ticket?: string, public serverNow?: string) { super(message); }
}

let bridgeLoading: Promise<void> | undefined;
function isBundledWebView() {
  return ['appdir', '0.0.0.1', 'appassets.androidplatform.net'].includes(location.hostname);
}

export async function bridge() {
  if (isBundledWebView() && !window.HybridWebView) {
    bridgeLoading ??= new Promise<void>((resolve, reject) => {
      const script = document.createElement('script');
      script.src = '/_framework/hybridwebview.js';
      script.onload = () => resolve();
      script.onerror = () => reject(new Error('بارگذاری ارتباط امن با دستگاه انجام نشد. برنامه را دوباره باز کنید.'));
      document.head.append(script);
    }).catch(error => { bridgeLoading = undefined; throw error; });
    await bridgeLoading;
  }
  return window.HybridWebView;
}

async function readSession(): Promise<Session | null> {
  const native = await bridge();
  return decodeSession(native ? await native.InvokeDotNet('ReadSession') : localStorage.getItem(storageKey));
}

function decodeSession(raw: unknown): Session | null {
  if (!raw || typeof raw !== 'string') return null;
  try {
    const value = JSON.parse(raw);
    return typeof value.refreshToken === 'string' && value.refreshToken ? value : null;
  } catch { return null; }
}

async function persist(value: Session | null, onlyIfRefreshToken?: string) {
  const native = await bridge();
  if (onlyIfRefreshToken !== undefined) {
    const saved = decodeSession(native ? await native.InvokeDotNet('ReadSession') : localStorage.getItem(storageKey));
    if (saved?.refreshToken !== onlyIfRefreshToken) return;
  }
  if (native) await native.InvokeDotNet('WriteSession', [value ? JSON.stringify(value) : null]);
  else if (value) localStorage.setItem(storageKey, JSON.stringify(value));
  else localStorage.removeItem(storageKey);
}

export async function authRequest(path: string, body?: unknown, token?: string, signal?: AbortSignal) {
  const response = await fetch(`${apiBase}/api/authentication/${path}`, {
    method: body === undefined ? 'GET' : 'POST',
    headers: { ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body), cache: 'no-store',
    signal: signal ? AbortSignal.any([signal, AbortSignal.timeout(15_000)]) : AbortSignal.timeout(15_000),
  });
  if (!response.ok) {
    const problem = await response.json().catch(() => ({}));
    const codes = Object.keys(problem.errors ?? {});
    let message = 'درخواست انجام نشد. دوباره تلاش کنید.';
    if (response.status === 401) message = 'ایمیل، رمز عبور یا کد ورود معتبر نیست؛ تأیید ایمیل را هم بررسی کنید.';
    if (response.status === 429) message = 'تعداد تلاش‌ها زیاد است. کمی بعد دوباره تلاش کنید.';
    if (response.status === 503) message = 'ورود با گوگل در حال حاضر در دسترس نیست.';
    if (codes.some(code => code.startsWith('Password'))) message = 'رمز عبور باید حداقل ۶ نویسه و شامل حرف بزرگ، حرف کوچک، عدد و نشانه باشد.';
    if (codes.some(code => code.startsWith('Duplicate'))) message = 'این ایمیل قبلاً ثبت شده است. وارد حساب شوید.';
    if (codes.includes('InvalidToken')) message = 'کد بازیابی معتبر نیست یا منقضی شده است.';
    if (problem.code === 'account_link_required') message = 'ابتدا با رمز عبور وارد حساب شوید، سپس در تنظیمات حساب گوگل را متصل کنید.';
    if (problem.code === 'requires_two_factor' || problem.code === 'invalid_two_factor') message = 'کد تأیید دو مرحله‌ای حساب Rail را وارد کنید.';
    if (problem.code === 'session_active') message = 'یک نشست فعال برای این حساب وجود دارد.';
    if (problem.code === 'session_login_cooldown') message = 'مهلت ورود دوباره به این حساب هنوز نرسیده است.';
    if (problem.code === 'session_changed' || problem.code === 'session_proof_invalid') message = 'درخواست ورود دیگر معتبر نیست. دوباره وارد شوید.';
    throw new AuthError(response.status, problem.code, message, problem.retryAt, problem.ticket, problem.serverNow);
  }
  return response;
}

async function acceptTokens(tokens: Tokens, expectedGeneration: number, previousRefreshToken?: string) {
  if (expectedGeneration !== generation) return;
  if (!tokens.accessToken || !tokens.refreshToken || !Number.isFinite(tokens.expiresIn)) throw new Error('پاسخ ورود معتبر نیست.');
  const next = { refreshToken: tokens.refreshToken, user: user.value };
  await persist(next, previousRefreshToken);
  if (expectedGeneration !== generation) { await persist(session, next.refreshToken); return; }
  session = next;
  accessToken = tokens.accessToken;
  expiresAt = Date.now() + tokens.expiresIn * 1000;
}

async function clearSession(onlyIfRefreshToken?: string) {
  generation++;
  session = null;
  accessToken = '';
  expiresAt = 0;
  user.value = null;
  isAdmin.value = false;
  await persist(null, onlyIfRefreshToken);
}

async function clearRevokedSession(expectedGeneration: number) {
  if (expectedGeneration !== generation || !session) return;
  // An old browser tab must never delete a session another tab just opened.
  const clearing = clearSession(session.refreshToken);
  sessionEnded.value++;
  await clearing;
}

async function refresh() {
  if (!session) return;
  if (!refreshing) {
    const current = generation;
    const refreshToken = session.refreshToken;
    refreshing = (async () => {
      try {
        const response = await authRequest('refresh', { refreshToken });
        await acceptTokens(await response.json(), current, refreshToken);
      } catch (error) {
        if (error instanceof AuthError && error.status === 401) await clearRevokedSession(current);
        throw error;
      } finally { refreshing = undefined; }
    })();
  }
  await refreshing;
}

// All protected API calls can share this function, including future saved-item APIs.
export async function authenticatedFetch(path: string, init: RequestInit = {}) {
  await initializeAuth();
  const current = generation;
  if (session && Date.now() >= expiresAt - 60_000) await refresh();
  const send = () => {
    init.signal?.throwIfAborted();
    if (current !== generation) throw new AuthError(401, undefined, 'نشست تغییر کرده است. دوباره تلاش کنید.');
    const headers = new Headers(init.headers);
    if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`);
    return fetch(`${apiBase}${path}`, { ...init, headers, cache: 'no-store' });
  };
  let response = await send();
  if (response.status === 401 && session && current === generation) { await refresh(); response = await send(); }
  return response;
}

async function loadUser(confirmedGoogleLink = false) {
  const current = generation;
  const response = await authRequest('me', undefined, accessToken);
  const account: Account = await response.json();
  if (current !== generation || !session) return;
  if (typeof account.googleLinked !== 'boolean') {
    account.googleLinked = confirmedGoogleLink ? true
      : session.user?.id === account.id ? session.user.googleLinked : undefined;
  }
  const next = { ...session, user: account };
  await persist(next, next.refreshToken);
  if (current !== generation) { await persist(session, next.refreshToken); return; }
  session = next;
  user.value = account;
  isAdmin.value = account.roles?.includes('Admin') === true;
}

export function initializeAuth(): Promise<void> {
  initialization ??= (async () => {
    try {
      session = await readSession();
      user.value = session?.user ?? null;
      if (session) { await refresh(); await loadUser(); }
    } catch { /* Keep the saved account when offline; never treat a cached name as authorization. */ }
    finally { ready.value = true; }
  })();
  return initialization;
}

export async function ensureSignedIn() {
  await initializeAuth();
  if (!session) return false;
  try {
    if (Date.now() >= expiresAt - 60_000) await refresh();
    if (session && !user.value) await loadUser();
  } catch { /* A transient refresh failure can leave a valid token. */ }
  return Boolean(session && user.value && accessToken && Date.now() < expiresAt);
}

export async function resumeAuth() {
  await initializeAuth();
  if (!session) return;
  try {
    if (Date.now() >= expiresAt - 60_000) await refresh();
    await loadUser();
  } catch { /* Transient network failures must not erase the saved session. */ }
}

export async function checkActiveSession() {
  // Avoid initializing authentication on otherwise public pages only to poll it.
  if (!session) return;
  checkingSession ??= (async () => {
    const current = generation;
    try {
      if (Date.now() >= expiresAt - 60_000) await refresh();
      if (current === generation && session) await authRequest('session/status', undefined, accessToken);
    } catch (error) {
      if (error instanceof AuthError && error.status === 401) await clearRevokedSession(current);
    } finally { checkingSession = undefined; }
  })();
  await checkingSession;
}

async function completeSession(ticket: string, signal?: AbortSignal) {
  const native = await bridge();
  const signature = await native?.InvokeDotNet('SignInstallationTicket', [ticket]) ?? await signInstallationTicket(ticket);
  return await authRequest('session/complete', { ticket, signature }, undefined, signal);
}

async function readInstallationPublicKey() {
  const native = await bridge();
  return await native?.InvokeDotNet('ReadInstallationPublicKey') ?? await installationPublicKey();
}

async function acceptLoginResponse(response: Response, current: number, linked = false, signal?: AbortSignal) {
  let result = await response.json();
  if (response.status === 202 && result.code === 'session_proof_required') {
    if (current !== generation) return;
    result = await (await completeSession(result.ticket, signal)).json();
  }
  if (current === generation) isAdmin.value = false;
  await acceptTokens(result, current);
  if (current === generation) await loadUser(linked);
}

export async function login(email: string, password: string, twoFactorCode?: string, twoFactorRecoveryCode?: string) {
  await initializeAuth();
  const current = ++generation;
  const response = await authRequest('login', {
    email, password, twoFactorCode, twoFactorRecoveryCode, installationPublicKey: await readInstallationPublicKey(),
  });
  await acceptLoginResponse(response, current);
}

export async function switchSession(ticket: string) {
  const current = ++generation;
  await acceptLoginResponse(await completeSession(ticket), current);
}

export async function logout() {
  if (session && accessToken && Date.now() >= expiresAt - 60_000) await refresh().catch(() => {});
  const token = accessToken;
  // Clear this device even when offline. Online logout also revokes server refresh tokens.
  await clearSession(session?.refreshToken);
  if (token) await authRequest('logout', {}, token).catch(() => {});
}

export async function googleLogin(signal: AbortSignal, code: () => { twoFactorCode?: string; twoFactorRecoveryCode?: string }, link = false,
  onTwoFactor?: () => void) {
  // Open the browser popup before yielding the click gesture.
  const usesNative = isBundledWebView() || !!window.HybridWebView;
  let popup = usesNative ? null : window.open('about:blank', '_blank');
  if (!usesNative && !popup) throw new Error('برای ورود با گوگل، باز شدن پنجرهٔ جدید را در مرورگر مجاز کنید.');
  if (popup) popup.opener = null;
  const returnToPage = () => {
    if (!popup) return;
    popup.close();
    popup = null;
    window.focus();
  };
  try {
    await initializeAuth();
    if (link && Date.now() >= expiresAt - 60_000) await refresh();
    const native = await bridge();
    const current = generation;
    const publicKey = link ? undefined : await readInstallationPublicKey();
    const startPath = link ? 'google/link/start' : 'google/start';
    const response = await authRequest(native ? `${startPath}?returnToApp=true` : startPath, {}, link ? accessToken : undefined, signal);
    const flow = await response.json();
    const url = new URL(flow.authorizationUrl);
    if (url.protocol !== 'https:') throw new Error('نشانی ورود باید امن باشد.');
    if (native && flow.returnToApp === true) {
      const stop = () => { void native.InvokeDotNet('CloseGoogleSignIn', [flow.sessionId]).catch(() => {}); };
      signal.throwIfAborted();
      signal.addEventListener('abort', stop, { once: true });
      try {
        const completed = await native.InvokeDotNet('OpenGoogleSignIn', [url.href, flow.sessionId]);
        signal.throwIfAborted();
        if (completed !== true) throw new DOMException('Cancelled', 'AbortError');
      } finally {
        signal.removeEventListener('abort', stop);
      }
    } else if (native) await native.InvokeDotNet('OpenAuthenticationBrowser', [url.href]);
    else if (popup) popup.location.href = url.href;
    while (Date.now() < Date.parse(flow.expiresAt)) {
      await new Promise<void>((resolve, reject) => {
        if (signal.aborted) { reject(new DOMException('Cancelled', 'AbortError')); return; }
        const abort = () => { clearTimeout(timer); reject(new DOMException('Cancelled', 'AbortError')); };
        const timer = setTimeout(() => { signal.removeEventListener('abort', abort); resolve(); }, 2000);
        signal.addEventListener('abort', abort, { once: true });
      });
      try {
        const result = await authRequest('google/exchange', {
          sessionId: flow.sessionId, exchangeKey: flow.exchangeKey, installationPublicKey: publicKey, ...code(),
        }, link ? accessToken : undefined, signal);
        if (result.status === 202 && (await result.clone().json()).status === 'pending') continue;
        returnToPage();
        if (!link) {
          await acceptLoginResponse(result, current, true, signal);
        } else if (current === generation && user.value) {
          user.value = { ...user.value, googleLinked: true };
          await loadUser(true).catch(() => { /* The exchange already confirmed the link. */ });
        }
        return;
      } catch (error) {
        if (error instanceof AuthError && ['requires_two_factor', 'invalid_two_factor'].includes(error.code ?? '')) {
          if (!onTwoFactor) throw error;
          returnToPage();
          onTwoFactor?.(); continue;
        }
        throw error;
      }
    }
    throw new Error('زمان ورود با گوگل تمام شد. دوباره تلاش کنید.');
  } finally { returnToPage(); }
}

export function useAuth() {
  return { user: readonly(user), ready: readonly(ready), isAdmin: readonly(isAdmin), sessionEnded: readonly(sessionEnded), logout };
}
