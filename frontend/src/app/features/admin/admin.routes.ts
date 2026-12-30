import { Routes } from '@angular/router';
import { Admin } from './admin';

export const adminRoutes: Routes = [
  {
    path: '',
    component: Admin,
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./pages/dashboard/dashboard-page').then((m) => m.DashboardPage),
      },
      {
        path: 'quota',
        loadComponent: () => import('./pages/quota/quota-page').then((m) => m.QuotaPage),
      },
      {
        path: 'users',
        loadComponent: () => import('./pages/users/users-page').then((m) => m.UsersPage),
      },
      {
        path: 'users/:id',
        loadComponent: () =>
          import('./pages/user-detail/user-detail-page').then((m) => m.UserDetailPage),
      },
      {
        path: 'receipts',
        loadComponent: () => import('./pages/receipts/receipts-page').then((m) => m.ReceiptsPage),
      },
      {
        path: 'processing',
        loadComponent: () =>
          import('./pages/processing/processing-page').then((m) => m.ProcessingPage),
      },
      {
        path: 'merchants',
        loadComponent: () =>
          import('./pages/merchants/merchants-page').then((m) => m.MerchantsPage),
      },
      {
        path: 'rules',
        loadComponent: () => import('./pages/rules/rules-page').then((m) => m.RulesPage),
      },
      {
        path: 'health',
        loadComponent: () => import('./pages/health/health-page').then((m) => m.HealthPage),
      },
      {
        path: 'audit',
        loadComponent: () => import('./pages/audit/audit-page').then((m) => m.AuditPage),
      },
      {
        path: 'settings',
        loadComponent: () => import('./pages/settings/settings-page').then((m) => m.SettingsPage),
      },
    ],
  },
];
