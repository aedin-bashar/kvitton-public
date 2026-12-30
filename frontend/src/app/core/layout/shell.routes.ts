import { Routes } from '@angular/router';
import { authGuard } from '../auth/auth.guards';
import { HOME_ROUTE } from '../auth/auth.paths';
import { AppShell } from './app-shell';

export const shellRoutes: Routes = [
  {
    path: '',
    component: AppShell,
    canActivate: [authGuard],
    children: [
      {
        path: HOME_ROUTE.slice(1),
        loadComponent: () => import('../../features/home/pages/home/home').then((m) => m.Home),
      },
      {
        path: 'receipts',
        loadComponent: () =>
          import('../../features/receipts/pages/list/receipt-list').then((m) => m.ReceiptList),
      },
      {
        path: 'receipts/:id',
        loadComponent: () =>
          import('../../features/receipts/pages/detail/receipt-detail').then(
            (m) => m.ReceiptDetail,
          ),
      },
      {
        path: 'receipts/:id/review',
        loadComponent: () =>
          import('../../features/receipts/pages/review/receipt-review').then(
            (m) => m.ReceiptReview,
          ),
      },
      {
        path: 'receipts/:id/duplicate',
        loadComponent: () =>
          import('../../features/receipts/pages/duplicate/receipt-duplicate').then(
            (m) => m.ReceiptDuplicate,
          ),
      },
      {
        path: 'receipts/:id/delete',
        loadComponent: () =>
          import('../../features/receipts/pages/delete/receipt-delete').then(
            (m) => m.ReceiptDelete,
          ),
      },
      {
        path: 'search',
        loadComponent: () =>
          import('../../features/search/pages/search/search-page').then((m) => m.SearchPage),
      },
      {
        path: 'insights/merchants/:id',
        loadComponent: () =>
          import('../../features/insights/pages/merchant/merchant-page').then(
            (m) => m.MerchantPage,
          ),
      },
      {
        path: 'insights',
        loadComponent: () =>
          import('../../features/insights/pages/hub/insights-hub-page').then(
            (m) => m.InsightsHubPage,
          ),
      },
      {
        path: 'insights/spending',
        loadComponent: () =>
          import('../../features/insights/pages/spending/spending-page').then(
            (m) => m.SpendingPage,
          ),
      },
      {
        path: 'insights/categories',
        loadComponent: () =>
          import('../../features/insights/pages/categories/categories-page').then(
            (m) => m.CategoriesPage,
          ),
      },
      {
        path: 'insights/merchants',
        loadComponent: () =>
          import('../../features/insights/pages/merchants/merchants-page').then(
            (m) => m.MerchantsPage,
          ),
      },
      {
        path: 'insights/items',
        loadComponent: () =>
          import('../../features/insights/pages/items/items-page').then((m) => m.ItemsPage),
      },
      {
        path: 'insights/vat',
        loadComponent: () =>
          import('../../features/insights/pages/vat/vat-page').then((m) => m.VatPage),
      },
      {
        path: 'map',
        loadComponent: () =>
          import('../../features/insights/pages/map/map-page').then((m) => m.MapPage),
      },
      {
        path: 'map/receipt/:receiptId',
        loadComponent: () =>
          import('../../features/insights/pages/map/map-page').then((m) => m.MapPage),
      },
      {
        path: 'insights/map',
        loadComponent: () =>
          import('../../features/insights/pages/map/map-page').then((m) => m.MapPage),
      },
      {
        path: 'settings/categories',
        loadComponent: () =>
          import('../../features/settings/pages/categories/categories-settings').then(
            (m) => m.CategoriesSettings,
          ),
      },
      {
        path: 'more',
        loadComponent: () => import('../../features/settings/pages/more/more').then((m) => m.More),
      },
      {
        path: 'settings/profile',
        loadComponent: () =>
          import('../../features/settings/pages/profile/profile-settings').then(
            (m) => m.ProfileSettings,
          ),
      },
      {
        path: 'settings/preferences',
        loadComponent: () =>
          import('../../features/settings/pages/preferences/preferences-settings').then(
            (m) => m.PreferencesSettings,
          ),
      },
      {
        path: 'settings/security',
        loadComponent: () =>
          import('../../features/settings/pages/security/security-settings').then(
            (m) => m.SecuritySettings,
          ),
      },
      {
        path: 'settings/data',
        loadComponent: () =>
          import('../../features/settings/pages/data/data-settings').then((m) => m.DataSettings),
      },
      { path: 'budgets', redirectTo: HOME_ROUTE, pathMatch: 'full' },
      {
        path: 'warranties',
        loadComponent: () =>
          import('../../features/warranties/pages/warranties/warranties-page').then(
            (m) => m.WarrantiesPage,
          ),
      },
      {
        path: 'export',
        loadComponent: () =>
          import('../../features/export/pages/export/export-page').then((m) => m.ExportPage),
      },
    ],
  },
  {
    path: 'capture',
    canActivate: [authGuard],
    loadComponent: () =>
      import('../../features/capture/pages/capture/capture').then((m) => m.Capture),
  },
  {
    path: 'offline',
    canActivate: [authGuard],
    loadComponent: () =>
      import('../../features/capture/pages/offline/offline-page').then((m) => m.OfflinePage),
  },
];
