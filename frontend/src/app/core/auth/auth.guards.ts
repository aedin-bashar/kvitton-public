import { inject } from '@angular/core';
import { CanActivateFn, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from './auth.service';
import { KvittonRole } from './auth.models';
import { HOME_ROUTE, LOGIN_ROUTE } from './auth.paths';

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth
    .ensureSession()
    .pipe(map((user) => (user !== null ? true : loginRedirect(router, state))));
};

export const anonymousGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth
    .ensureSession()
    .pipe(map((user) => (user === null ? true : router.createUrlTree([HOME_ROUTE]))));
};

export const adminGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.ensureSession().pipe(
    map((user) => {
      if (user === null) {
        return loginRedirect(router, state);
      }

      if (!user.roles.includes(KvittonRole.Admin)) {
        return router.createUrlTree([HOME_ROUTE]);
      }

      return true;
    }),
  );
};

function loginRedirect(router: Router, state: RouterStateSnapshot): UrlTree {
  return router.createUrlTree([LOGIN_ROUTE], { queryParams: { returnUrl: state.url } });
}
