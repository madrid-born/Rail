import { apiBase } from './api';
import { AuthError, authenticatedFetch } from './auth';

export const feedbackKinds = { bug: 'اشکال در برنامه', suggestion: 'پیشنهاد', information: 'اطلاعات نادرست' };
export type FeedbackKind = keyof typeof feedbackKinds;

export const informationAreas = {
  station: 'اطلاعات ایستگاه', network: 'خطوط و شبکهٔ مترو', timetable: 'زمان‌بندی و حرکت قطارها',
  trip: 'مسیریابی و زمان سفر', map: 'نقشه و مکان‌ها', notice: 'اطلاعیه‌ها و وضعیت سرویس',
  fare: 'کرایه', other: 'سایر اطلاعات',
};
export type InformationArea = keyof typeof informationAreas;
export const featureAreas = {
  map: 'نقشه و موقعیت‌یابی', station: 'ایستگاه‌ها و قطارها', trip: 'سفر', saved: 'ذخیره‌شده‌ها',
  account: 'حساب و ورود', settings: 'تنظیمات و نمایش', notice: 'اعلان‌ها و به‌روزرسانی',
  contributions: 'مشارکت در تکمیل داده‌ها', admin: 'پنل مدیریت', other: 'سایر',
};

const fieldLabels = {
  screen: 'صفحه', platform: 'سکو یا مرورگر', version: 'نسخهٔ برنامه',
  station: 'ایستگاه', stationId: 'شناسهٔ ایستگاه', line: 'خط', lineId: 'شناسهٔ خط',
  routeId: 'شناسهٔ مسیر', branch: 'شاخه یا مسیر', direction: 'جهت حرکت',
  detail: 'بخش موردنظر', carriageDoor: 'واگن و شمارهٔ در', dateTime: 'تاریخ و ساعت به وقت تهران',
  tripId: 'شناسهٔ قطار', from: 'مبدأ', to: 'مقصد', via: 'ایستگاه‌های میانی انتخاب‌شده',
  access: 'شیوهٔ رسیدن به ایستگاه', exit: 'شیوهٔ رسیدن از ایستگاه به مقصد', timeMode: 'مبنای زمان سفر',
  leg: 'بخش سفر', query: 'عبارت جست‌وجو', place: 'نام مکان', pin: 'نشانی یا مختصات مکان',
  noticeId: 'شناسه یا عنوان اطلاعیه', shownFare: 'کرایهٔ نمایش‌داده‌شده', expectedFare: 'کرایهٔ درست',
  featureIds: 'شناسه‌های مرتبط',
};
type FeedbackField = keyof typeof fieldLabels;
export type FeedbackContext = Partial<Record<FeedbackField, string>>;
export const informationFields: Record<keyof typeof informationAreas, readonly FeedbackField[]> = {
  station: ['station', 'detail', 'line', 'direction', 'carriageDoor'],
  network: ['line', 'branch', 'station', 'direction'],
  timetable: ['station', 'line', 'direction', 'dateTime', 'tripId'],
  trip: ['from', 'to', 'via', 'dateTime', 'timeMode', 'access', 'exit', 'leg'],
  map: ['query', 'place', 'pin'],
  notice: ['noticeId', 'line', 'station', 'dateTime'],
  fare: ['line', 'branch', 'dateTime', 'shownFare', 'expectedFare'],
  other: ['detail'],
};
export const informationHints: Record<keyof typeof informationAreas, string> = {
  station: 'مثلاً نام یا وضعیت ایستگاه، موقعیت ورودی، آسانسور، پله‌برقی یا راهنمای درهای قطار.',
  network: 'مثلاً رنگ خط، ترتیب ایستگاه‌ها، تقاطع، شاخه یا وضعیت بهره‌برداری.',
  timetable: 'مثلاً اولین یا آخرین قطار، زمان رسیدن، قطار سریع‌السیر، تعطیلی یا موقعیت تقریبی قطار.',
  trip: 'مثلاً مسیر پیدا نشده، تعویض خط نادرست، زمان انتظار یا راهنمای پیاده‌روی و مسیر خیابانی.',
  map: 'مثلاً نتیجهٔ جست‌وجو، خیابان، محله، مکان دیدنی، ایستگاه اتوبوس یا سنجاق روی نقشه.',
  notice: 'مثلاً متن یا زمان اطلاعیه، تعطیلی، اختلال سرویس یا ایستگاه‌های تحت تأثیر.',
  fare: 'مسیر و مبلغی که ریل نشان داد را با کرایهٔ درست مقایسه کنید.',
  other: 'بگویید اطلاعات را در کدام بخش دیدید.',
};

export const feedbackFieldLabel = (field: string) => fieldLabels[field as FeedbackField] ?? field;
export const feedbackAreaLabel = (kind: FeedbackKind, area?: string | null) => area
  ? (kind === 'information' ? informationAreas[area as keyof typeof informationAreas] : featureAreas[area as keyof typeof featureAreas]) ?? area
  : '';
export const feedbackDate = new Intl.DateTimeFormat('fa-IR', { timeZone: 'Asia/Tehran', dateStyle: 'medium', timeStyle: 'short' });
export const feedbackPageSize = 25;

export interface FeedbackSummary {
  id: string;
  kind: FeedbackKind;
  area: string | null;
  preview: string;
  createdAtUtc: string;
  readAtUtc: string | null;
  replyCount: number;
}
export interface FeedbackMessage { message: string; createdAtUtc: string }
export interface FeedbackDetails extends Omit<FeedbackSummary, 'preview' | 'replyCount'> {
  description: string;
  context: Record<string, string>;
  replies: FeedbackMessage[];
}
export interface AdminFeedbackDetails {
  report: FeedbackDetails;
  isGuest: boolean;
  guestEmail: string | null;
  reporter: { id: string; userName: string | null; displayName: string | null; email: string | null } | null;
  readById: string | null;
  replies: (FeedbackMessage & { authorId: string | null; emailStatus: 'sent' | 'unconfirmed' | null })[];
}
export interface FeedbackPage { items: FeedbackSummary[]; hasMore: boolean }

export async function feedbackRequest<T>(path: string, signedIn: boolean, signal: AbortSignal, method = 'GET', body?: unknown): Promise<T> {
  const init: RequestInit = {
    method, signal, cache: 'no-store',
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  };
  const response = signedIn ? await authenticatedFetch(path, init) : await fetch(`${apiBase}${path}`, init);
  if (response.ok) return response.status === 204 ? undefined as T : response.json();
  const messages: Record<number, string> = {
    400: 'اطلاعات واردشده را بررسی کنید.',
    401: 'نشست شما معتبر نیست. دوباره وارد حساب شوید.',
    403: 'دسترسی لازم برای این درخواست را ندارید.',
    404: 'گزارش پیدا نشد. اگر کد پیگیری وارد کرده‌اید، آن را بررسی کنید.',
    409: 'وضعیت گزارش تغییر کرده است. صفحه را تازه کنید.',
    429: 'تعداد درخواست‌ها زیاد است. چند دقیقهٔ دیگر دوباره تلاش کنید.',
  };
  throw new AuthError(response.status, undefined, messages[response.status] ?? 'درخواست انجام نشد. دوباره تلاش کنید.');
}

export function feedbackError(error: unknown) {
  return error instanceof AuthError ? error.message : 'ارتباط با سرور برقرار نشد. دوباره تلاش کنید.';
}

export function reportLink(kind: FeedbackKind, area: string, screen: string, context: FeedbackContext = {}) {
  return { name: 'feedback', query: { kind, area, screen, ...context } };
}

export function reportContext(query: Record<string, unknown>) {
  return Object.fromEntries(Object.keys(fieldLabels)
    .map(key => [key, query[key]] as const)
    .filter((entry): entry is readonly [string, string] => typeof entry[1] === 'string' && entry[1].length > 0)
    .map(([key, value]) => [key, value.slice(0, 400)]));
}
