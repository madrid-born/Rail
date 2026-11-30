import { AuthError, authenticatedFetch } from './auth';

export const kinds = { Announcement: 'اطلاعیه', Offer: 'پیشنهاد', OptionalUpdate: 'به‌روزرسانی اختیاری', MandatoryUpdate: 'به‌روزرسانی اجباری' };
export const statuses = { Active: 'فعال', Scheduled: 'زمان‌بندی‌شده', Disabled: 'غیرفعال', Expired: 'منقضی', Archived: 'بایگانی‌شده' };
export const audiences = { Everyone: 'همه', Guests: 'مهمان‌ها', SignedIn: 'کاربران واردشده', SelectedUsers: 'کاربران منتخب' };
export const rules = { EveryLaunch: 'هر بار اجرا', OncePerDevice: 'یک بار در هر دستگاه', OncePerAccount: 'یک بار در هر حساب' };
export const platforms = { Android: 'اندروید', Windows: 'ویندوز', Ios: 'iOS', MacCatalyst: 'مک' };

export interface NoticeInput {
  kind: keyof typeof kinds;
  audience: keyof typeof audiences;
  displayRule: keyof typeof rules | null;
  platform: keyof typeof platforms | null;
  title: string;
  message: string;
  actionLabel: string | null;
  actionUrl: string | null;
  targetVersion: string | null;
  minimumSupportedVersion: string | null;
  targetUserIds: string[];
  priority: number;
  enabled: boolean;
  startsAtUtc: string | null;
  endsAtUtc: string | null;
}

export interface NoticeRow {
  id: string;
  revision: string;
  kind: NoticeInput['kind'];
  title: string;
  status: keyof typeof statuses;
  recipientCount: number;
  accountDismissalCount: number;
}

export type NoticeDetails = NoticeInput & Omit<NoticeRow, 'recipientCount'>;
export interface NoticePage { total: number; items: NoticeRow[] }
export interface Recipient { userId: string; email: string | null }

export const noticePath = '/api/dashboard/notices';
export const managePath = '/api/admin/notices';
export const railDataPath = '/api/admin/rail-data';
export const pushPath = '/api/admin/push-notifications';
export const number = new Intl.NumberFormat('fa-IR');

const fieldLabels: Record<string, string> = {
  title: 'عنوان', message: 'متن', actionLabel: 'عنوان دکمه', actionUrl: 'پیوند', audience: 'مخاطبان',
  platform: 'سکو', targetVersion: 'نسخهٔ جدید', minimumSupportedVersion: 'حداقل نسخه',
  displayRule: 'دفعات نمایش', targetUserIds: 'گیرندگان', endsAtUtc: 'زمان پایان', priority: 'اولویت',
};

export async function adminRequest<T>(path: string, signal: AbortSignal, method = 'GET', body?: unknown): Promise<T> {
  const response = await authenticatedFetch(path, {
    method, signal,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (response.ok) return response.status === 204 ? undefined as T : response.json();

  const problem = await response.json().catch(() => ({}));
  const fields = Object.keys(problem.errors ?? {}).map(key => {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    return fieldLabels[field];
  }).filter(Boolean);
  const message = ({
    400: fields.length ? `این فیلدها را بررسی کنید: ${fields.join('، ')}.` : 'مقادیر واردشده را بررسی کنید.',
    401: 'نشست منقضی شده است. دوباره وارد حساب شوید.',
    403: 'دسترسی ادمین تأیید نشد. اگر نقش به‌تازگی اضافه شده، دوباره وارد حساب شوید.',
    404: 'مورد درخواستی پیدا نشد.',
    409: 'داده‌ها تغییر کرده‌اند یا با درخواست سازگار نیستند. وضعیت فعلی را دوباره بررسی کنید.',
    502: path === pushPath ? 'فایربیس ارسال را تأیید نکرد. پیام ممکن است ارسال شده باشد.' : 'دریافت داده از گیت‌هاب انجام نشد.',
    503: path === pushPath ? 'ارسال اعلان روی سرور پیکربندی نشده است.' : 'سرویس موقتاً در دسترس نیست.',
  } as Record<number, string>)[response.status] ?? 'درخواست انجام نشد. دوباره تلاش کنید.';
  throw new AuthError(response.status, undefined, message);
}

export function adminError(error: unknown) {
  return error instanceof AuthError ? error.message : 'ارتباط با سرور برقرار نشد. دوباره تلاش کنید.';
}
