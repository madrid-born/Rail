import type { Component } from 'vue';
import { createRouter, createWebHashHistory } from 'vue-router';
import { installMapPinNavigation } from './services/mapNavigation';
import { pages } from './navigation';
import type { PageName } from './navigation';
import MapPage from './pages/MapPage.vue';
import StationsPage from './pages/StationsPage.vue';
import SpecificStationPage from './pages/SpecificStationPage.vue';
import SavedPage from './pages/SavedPage.vue';
import SettingsPage from './pages/SettingsPage.vue';
import AuthPage from './pages/AuthPage.vue';
import TripPage from './pages/TripPage.vue';
import { ensureSignedIn, initializeAuth, useAuth } from './services/auth';

declare module 'vue-router' {
  interface RouteMeta {
    backFallback?: PageName | 'admin' | 'admin-contributions';
    requiresSignIn?: boolean;
    requiresAdmin?: boolean;
  }
}

const pageComponents: Record<PageName, Component> = {
  map: MapPage,
  stations: StationsPage,
  saved: SavedPage,
  settings: SettingsPage,
};

export const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', redirect: '/map' },
    { path: '/trip/new', name: 'new-trip', component: TripPage, meta: { title: 'سفر جدید' } },
    { path: '/stations/:stationId', name: 'specific-station', component: SpecificStationPage, meta: { title: 'جزئیات ایستگاه', backFallback: 'stations' } },
    { path: '/stations/:stationId/contribute', name: 'station-contribution', component: () => import('./pages/StationContributionPage.vue'),
      meta: { title: 'همکاری در تکمیل داده‌های ایستگاه', backFallback: 'stations', requiresSignIn: true } },
    { path: '/stations/:stationId/contribute/platform', name: 'station-contribution-platform', component: () => import('./pages/StationContributionPage.vue'),
      meta: { title: 'اطلاعات سکو', backFallback: 'stations', requiresSignIn: true } },
    { path: '/stations/:stationId/contribute/platform/:configurationId(\\d+)', name: 'station-contribution-configuration',
      component: () => import('./pages/StationContributionPage.vue'),
      meta: { title: 'اطلاعات سکو', backFallback: 'stations', requiresSignIn: true } },
    { path: '/stations/:stationId/contribute/entrance', name: 'station-contribution-entrance', component: () => import('./pages/StationContributionPage.vue'),
      meta: { title: 'اطلاعات ورودی', backFallback: 'stations', requiresSignIn: true } },
    { path: '/stations/routes/:routeId/today', name: 'route-today-trains', props: true,
      component: () => import('./pages/RouteTodayTrainsPage.vue'), meta: { title: 'قطارهای امروز', backFallback: 'stations' } },
    { path: '/login', name: 'login', component: AuthPage, meta: { title: 'ورود', backFallback: 'settings' } },
    { path: '/register', name: 'register', component: AuthPage, meta: { title: 'ساخت حساب', backFallback: 'settings' } },
    { path: '/recover', name: 'recover', component: AuthPage, meta: { title: 'بازیابی رمز عبور', backFallback: 'settings' } },
    { path: '/settings/account', name: 'account-edit', component: () => import('./pages/AccountEditPage.vue'), meta: { title: 'ویرایش حساب شخصی', backFallback: 'settings' } },
    { path: '/settings/feedback', name: 'feedback', component: () => import('./pages/FeedbackPage.vue'),
      meta: { title: 'گزارش مشکل و پیشنهاد', backFallback: 'settings' } },
    { path: '/settings/feedback/history', name: 'feedback-history', component: () => import('./pages/FeedbackHistoryPage.vue'),
      meta: { title: 'پیگیری گزارش‌ها', backFallback: 'settings' } },
    { path: '/settings/contribute', name: 'contribution-stations', component: () => import('./pages/ContributionStationsPage.vue'),
      meta: { title: 'جمع آوری داده', backFallback: 'settings' } },
    {
      path: '/settings/admin', name: 'admin', component: () => import('./pages/AdminPage.vue'),
      meta: { title: 'پنل ادمین', backFallback: 'settings', requiresAdmin: true },
      children: [
        { path: 'feedback', name: 'admin-feedback', component: () => import('./components/AdminFeedback.vue'),
          meta: { title: 'گزارش‌های کاربران', backFallback: 'admin' } },
        { path: 'notices', name: 'admin-notices', component: () => import('./components/AdminNotices.vue'),
          meta: { title: 'مدیریت اطلاعیه‌ها', backFallback: 'admin' } },
        { path: 'push', name: 'admin-push', component: () => import('./components/AdminPushNotifications.vue'),
          meta: { title: 'اعلان پوش', backFallback: 'admin' } },
        { path: 'metro-data', name: 'admin-metro-data', component: () => import('./components/AdminRailData.vue'),
          meta: { title: 'داده‌های مترو', backFallback: 'admin' } },
        { path: 'contributions', name: 'admin-contributions', component: () => import('./components/AdminContributionReview.vue'),
          meta: { title: 'داده های جمع آوری شده', backFallback: 'admin' } },
        { path: 'contributions/tickets', name: 'admin-contribution-tickets', component: () => import('./components/AdminContributionTickets.vue'),
          meta: { title: 'تیکت های جمع آوری داده', backFallback: 'admin-contributions' } },
        { path: 'contributions/:stationId(\\d+)', name: 'admin-contribution-station', component: () => import('./components/AdminContributionReview.vue'),
          meta: { title: 'داده های جمع آوری شده', backFallback: 'admin-contributions' } },
        { path: 'contributions/:stationId(\\d+)/entrances', name: 'admin-contribution-entrances', component: () => import('./components/AdminContributionReview.vue'),
          meta: { title: 'بررسی ورودی‌ها', backFallback: 'admin-contributions' } },
        { path: 'contributions/:stationId(\\d+)/platforms/:configurationId(\\d+)?', name: 'admin-contribution-platforms', component: () => import('./components/AdminContributionReview.vue'),
          meta: { title: 'بررسی سکوها', backFallback: 'admin-contributions' } },
      ],
    },
    ...pages.map(({ name, path, title }) => ({
      name, path, component: pageComponents[name], meta: { title },
    })),
    { path: '/:pathMatch(.*)*', redirect: '/map' },
  ],
  scrollBehavior: (_to, _from, savedPosition) => savedPosition ?? { top: 0 },
});

router.beforeEach(async to => {
  if (to.meta.requiresSignIn && !await ensureSignedIn()) {
    return { name: 'login', query: { returnTo: to.fullPath } };
  }
  if (!to.meta.requiresAdmin) return;
  await initializeAuth();
  if (!useAuth().isAdmin.value) return { name: 'settings', replace: true };
});

installMapPinNavigation(router);

router.afterEach(to => {
  document.title = `${to.meta.title} | Rail`;
});
