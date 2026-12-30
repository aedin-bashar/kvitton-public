import { ApplicationConfig, provideBrowserGlobalErrorListeners, isDevMode } from '@angular/core';
import { provideRouter, withNavigationErrorHandler } from '@angular/router';
import { recoverMissingChunk } from './core/chunk-recovery';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideEchartsCore } from 'ngx-echarts';

import { routes } from './app.routes';
import { provideServiceWorker } from '@angular/service-worker';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { apiBasePathInterceptor } from './core/interceptors/api-base-path.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withNavigationErrorHandler(recoverMissingChunk)),
    provideHttpClient(withFetch(), withInterceptors([authInterceptor, apiBasePathInterceptor])),
    provideEchartsCore({ echarts: () => import('./shared/charts/echarts').then((m) => m.echarts) }),
    // An unchanged worker keeps its old CSP. Bump v when SecurityHeaders changes worker access.
    provideServiceWorker('ngsw-worker.js?v=2', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
