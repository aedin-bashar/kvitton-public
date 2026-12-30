import { Routes } from '@angular/router';

export const legalRoutes: Routes = [
  {
    path: 'privacy',
    loadComponent: () => import('./pages/privacy/privacy-page').then((m) => m.PrivacyPage),
  },
  {
    path: 'terms',
    loadComponent: () => import('./pages/terms/terms-page').then((m) => m.TermsPage),
  },
  { path: '', pathMatch: 'full', redirectTo: 'privacy' },
];
