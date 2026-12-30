import { DOCUMENT, inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';

export const apiBasePathInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) {
    return next(request);
  }

  const basePath = new URL(inject(DOCUMENT).baseURI).pathname.replace(/\/$/, '');
  return next(request.clone({ url: `${basePath}${request.url}` }));
};
