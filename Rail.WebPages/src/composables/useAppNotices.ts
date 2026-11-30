import { onMounted, shallowReadonly, shallowRef, watch } from 'vue';
import { apiBase } from '../services/api';
import { authenticatedFetch, bridge, initializeAuth, useAuth } from '../services/auth';

declare const __RAIL_PREVIEW_VERSION__: string;

export interface AppNotice {
  id: string;
  kind: 'Announcement' | 'Offer' | 'OptionalUpdate' | 'MandatoryUpdate';
  title: string;
  message: string;
  displayRule: 'EveryLaunch' | 'OncePerDevice' | 'OncePerAccount' | null;
  actionLabel: string | null;
  actionUrl: string | null;
  targetVersion: string | null;
}

interface NoticeFeed {
  requiredUpdate: AppNotice | null;
  notices: AppNotice[];
}

const storageKey = 'rail.app-notices.v1';
const endpoint = '/api/app/notices';
const requestTimeout = 5_000;

function previewPlatform() {
  const agent = navigator.userAgent;
  if (/Android/i.test(agent)) return 'Android';
  if (/iPad|iPhone|iPod/i.test(agent) || (/Macintosh/i.test(agent) && navigator.maxTouchPoints > 1)) return 'Ios';
  if (/Windows/i.test(agent)) return 'Windows';
  if (/Macintosh/i.test(agent)) return 'MacCatalyst';
  return '';
}

function readRemembered(value: unknown): string[] {
  if (typeof value !== 'string') return [];
  try {
    const parsed: unknown = JSON.parse(value);
    return Array.isArray(parsed) ? parsed.filter((key): key is string => typeof key === 'string') : [];
  } catch { return []; }
}

async function loadClient() {
  const native = await bridge();
  const descriptor = native
    ? await native.InvokeDotNet('ReadAppNoticeClient')
    : `${previewPlatform()}:${__RAIL_PREVIEW_VERSION__}`;
  if (typeof descriptor !== 'string') return;
  const [platform, version] = descriptor.split(':');
  if (!platform || !['Android', 'Windows', 'Ios', 'MacCatalyst'].includes(platform) ||
      !version || !/^[0-9]+(?:\.[0-9]+){1,3}$/.test(version)) return;

  const remembered = new Set<string>();
  try {
    for (const key of readRemembered(localStorage.getItem(storageKey))) remembered.add(key);
  } catch { /* Local storage can be unavailable. */ }
  if (native) {
    try {
      const saved = await native.InvokeDotNet('ReadAppNoticePreferences');
      for (const key of readRemembered(saved)) remembered.add(key);
    } catch { /* Keep the WebView copy when device storage is unavailable. */ }
  }
  return { native, platform, query: new URLSearchParams({ platform, version }).toString(), remembered };
}

export function useAppNotices() {
  const { ready, user } = useAuth();
  const notice = shallowRef<AppNotice | null>(null);
  const shown = new Set<string>();
  let clientPromise: ReturnType<typeof loadClient> | undefined;
  let client: Awaited<ReturnType<typeof loadClient>>;
  let accountSignal: AbortSignal | undefined;

  onMounted(() => void initializeAuth());
  watch([ready, () => user.value?.id], async ([initialized, accountId], _, onCleanup) => {
    if (!initialized) return;
    const current = new AbortController();
    const signal = current.signal;
    accountSignal = signal;
    onCleanup(() => current.abort());
    if (notice.value?.kind !== 'MandatoryUpdate') notice.value = null;

    try {
      clientPromise ??= loadClient();
      client = await clientPromise;
      if (!client || signal.aborted) return;
      const path = `${endpoint}?${client.query}`;
      const options = { signal: AbortSignal.any([signal, AbortSignal.timeout(requestTimeout)]), cache: 'no-store' as const };
      const response = accountId ? await authenticatedFetch(path, options) : await fetch(`${apiBase}${path}`, options);
      if (!response.ok) return;
      const feed: NoticeFeed = await response.json();
      if (signal.aborted || user.value?.id !== accountId) return;
      notice.value = feed.requiredUpdate ?? feed.notices.find(candidate =>
        !shown.has(candidate.id) &&
        !(candidate.displayRule === 'OncePerDevice' && client?.remembered.has(`notice:${candidate.id}`)) &&
        !(candidate.kind === 'OptionalUpdate' && client?.remembered.has(`update:${client.platform}:${candidate.targetVersion}`)),
      ) ?? null;
    } catch { /* Notices must not hold up app startup when the API is unavailable. */ }
  }, { immediate: true });

  function remember(key: string) {
    if (!client) return;
    client.remembered.add(key);
    const data = JSON.stringify([...client.remembered]);
    try { localStorage.setItem(storageKey, data); } catch { /* Native storage can still succeed. */ }
    void client.native?.InvokeDotNet('WriteAppNoticePreferences', [data]).catch(() => {});
  }

  function markShown(item: AppNotice) {
    shown.add(item.id);
    if (item.displayRule === 'OncePerDevice') remember(`notice:${item.id}`);
  }

  function dismiss(item: AppNotice, skipVersion = false) {
    if (notice.value !== item || item.kind === 'MandatoryUpdate') return;
    notice.value = null;
    if (skipVersion && item.kind === 'OptionalUpdate' && item.targetVersion && client)
      remember(`update:${client.platform}:${item.targetVersion}`);
    if (item.displayRule === 'OncePerAccount' && client && user.value && accountSignal) {
      const signal = AbortSignal.any([accountSignal, AbortSignal.timeout(requestTimeout)]);
      void authenticatedFetch(`${endpoint}/${encodeURIComponent(item.id)}/dismissal?${client.query}`, {
        method: 'PUT', signal,
      }).catch(() => {});
    }
  }

  async function openLink(item: AppNotice) {
    if (!item.actionUrl || notice.value !== item) return false;
    try {
      const url = new URL(item.actionUrl);
      if (url.protocol !== 'https:' || url.username || url.password) return false;
      if (client?.native) return await client.native.InvokeDotNet('OpenAppNoticeLink', [url.href]) === true;
      window.open(url.href, '_blank', 'noopener,noreferrer');
      return true;
    } catch { return false; }
  }

  return { notice: shallowReadonly(notice), markShown, dismiss, openLink };
}
