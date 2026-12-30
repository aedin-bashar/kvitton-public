import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { forkJoin, of } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminMerchantsApi, AdminMerchantSummary } from '../../data-access/admin-merchants';
import { AdminCategory, AdminRulesApi } from '../../data-access/admin-rules';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface MerchantRow {
  readonly id: string;
  readonly canonicalName: string;
  readonly normalisedKey: string;
  readonly address: string;
  readonly street: string;
  readonly postalCode: string;
  readonly city: string;
  readonly countryCode: string;
  readonly geocodeChip: string;
  readonly geocodeLabel: string;
  readonly receiptCount: number;
  readonly defaultCategoryName: string;
}

const PAGE_SIZE = 25;

@Component({
  selector: 'app-merchants-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './merchants-page.html',
})
export class MerchantsPage {
  private readonly api = inject(AdminMerchantsApi);
  private readonly rulesApi = inject(AdminRulesApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<
    Slot<{
      rows: readonly AdminMerchantSummary[];
      totalCount: number;
      missingCoordinates: number;
    }>
  >(null);
  private readonly categories = signal<readonly AdminCategory[]>([]);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly search = signal('');
  protected readonly onlyFailedGeocoding = signal(false);
  protected readonly pageNumber = signal(1);

  protected readonly editingId = signal<string | null>(null);
  protected readonly editStreet = signal('');
  protected readonly editPostalCode = signal('');
  protected readonly editCity = signal('');
  protected readonly editCountryCode = signal('');
  protected readonly editSaving = signal(false);

  protected readonly mergingId = signal<string | null>(null);
  protected readonly mergeSurvivorId = signal('');
  protected readonly mergeSaving = signal(false);
  protected readonly mergeResult = signal<{
    receiptsRepointed: number;
    rulesRepointed: number;
  } | null>(null);

  protected readonly totalCount = () => {
    const value = this.data();

    return value === null || value === 'error' ? 0 : value.totalCount;
  };

  protected readonly missingCoordinates = () => {
    const value = this.data();

    return value === null || value === 'error' ? 0 : value.missingCoordinates;
  };

  protected readonly rows = (): readonly MerchantRow[] => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.rows.map((row) => this.toRow(row));
  };

  protected readonly otherRows = (excludingId: string): readonly MerchantRow[] =>
    this.rows().filter((row) => row.id !== excludingId);

  constructor() {
    this.load();
  }

  protected onSearch(term: string): void {
    this.search.set(term);
    this.pageNumber.set(1);
    this.load();
  }

  protected toggleFailedGeocoding(): void {
    this.onlyFailedGeocoding.set(!this.onlyFailedGeocoding());
    this.pageNumber.set(1);
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected previousPage(): void {
    if (this.pageNumber() > 1) {
      this.pageNumber.set(this.pageNumber() - 1);
      this.load();
    }
  }

  protected nextPage(): void {
    if (this.pageNumber() * PAGE_SIZE < this.totalCount()) {
      this.pageNumber.set(this.pageNumber() + 1);
      this.load();
    }
  }

  protected startEdit(row: MerchantRow): void {
    this.mergingId.set(null);
    this.editingId.set(row.id);
    this.editStreet.set(row.street);
    this.editPostalCode.set(row.postalCode);
    this.editCity.set(row.city);
    this.editCountryCode.set(row.countryCode);
  }

  protected cancelEdit(): void {
    this.editingId.set(null);
  }

  protected setEditStreet(value: string): void {
    this.editStreet.set(value);
  }

  protected setEditPostalCode(value: string): void {
    this.editPostalCode.set(value);
  }

  protected setEditCity(value: string): void {
    this.editCity.set(value);
  }

  protected setEditCountryCode(value: string): void {
    this.editCountryCode.set(value);
  }

  protected saveEdit(id: string): void {
    this.editSaving.set(true);

    this.api
      .correctAddress(id, {
        street: this.editStreet() || null,
        postalCode: this.editPostalCode() || null,
        city: this.editCity() || null,
        countryCode: this.editCountryCode() || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.editSaving.set(false);
          this.editingId.set(null);
          this.load();
        },
        error: () => this.editSaving.set(false),
      });
  }

  protected startMerge(id: string): void {
    this.editingId.set(null);
    this.mergeResult.set(null);
    this.mergingId.set(id);
    this.mergeSurvivorId.set('');
  }

  protected cancelMerge(): void {
    this.mergingId.set(null);
  }

  protected setMergeSurvivor(value: string): void {
    this.mergeSurvivorId.set(value);
  }

  protected confirmMerge(duplicateId: string): void {
    const survivorId = this.mergeSurvivorId();

    if (!survivorId) {
      return;
    }

    this.mergeSaving.set(true);

    this.api
      .merge(survivorId, duplicateId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (outcome) => {
          this.mergeSaving.set(false);
          this.mergingId.set(null);
          this.mergeResult.set({
            receiptsRepointed: outcome.receiptsRepointed,
            rulesRepointed: outcome.rulesRepointed,
          });
          this.load();
        },
        error: () => this.mergeSaving.set(false),
      });
  }

  private load(): void {
    this.failed.set(null);

    forkJoin({
      page: this.api.list({
        search: this.search() || undefined,
        geocoding: this.onlyFailedGeocoding() ? 'failed' : undefined,
        page: this.pageNumber(),
        pageSize: PAGE_SIZE,
      }),
      missing: this.api.list({ geocoding: 'failed', page: 1, pageSize: 1 }),
      categories: this.categories().length > 0 ? of(this.categories()) : this.rulesApi.categories(),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ page, missing, categories }) => {
          this.categories.set(categories);

          this.data.set({
            rows: page.merchants,
            totalCount: page.totalCount,
            missingCoordinates: missing.totalCount,
          });
        },
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toRow(merchant: AdminMerchantSummary): MerchantRow {
    const category = this.categories().find(
      (candidate) => candidate.id === merchant.defaultCategoryId,
    );

    return {
      id: merchant.id,
      canonicalName: merchant.canonicalName,
      normalisedKey: merchant.normalisedKey,
      address: [merchant.address, merchant.city].filter(Boolean).join(', ') || '—',
      street: merchant.address ?? '',
      postalCode: merchant.postalCode ?? '',
      city: merchant.city ?? '',
      countryCode: merchant.countryCode ?? '',
      geocodeChip: geocodeChipFor(merchant.geocodeStatus),
      geocodeLabel: this.geocodeLabel(merchant),
      receiptCount: merchant.receiptCount,
      defaultCategoryName: category ? this.categoryName(category) : '—',
    };
  }

  private categoryName(category: AdminCategory): string {
    return this.translations.language() === 'en' ? category.nameEn : category.nameSv;
  }

  private geocodeLabel(merchant: AdminMerchantSummary): string {
    if (
      merchant.geocodeStatus === 'Success' &&
      merchant.latitude !== null &&
      merchant.longitude !== null
    ) {
      return this.t('admin.merchants.geocodeSuccess', {
        lat: merchant.latitude.toFixed(2),
        lng: merchant.longitude.toFixed(2),
      });
    }

    if (merchant.geocodeStatus === 'NotFound' || merchant.geocodeStatus === 'Failed') {
      return this.t('admin.merchants.geocodeNotFound');
    }

    return this.t('admin.merchants.geocodeNotAttempted');
  }
}

function geocodeChipFor(status: string): string {
  switch (status) {
    case 'Success':
      return 'chip-saved';
    case 'NotFound':
    case 'Failed':
      return 'chip-failed';
    default:
      return 'chip-queued';
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
