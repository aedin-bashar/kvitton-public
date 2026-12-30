import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Observable, forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { DownloadedFile, ExportApi, ReportPeriod } from '../../data-access/export-api';
import { FileSaver } from '../../data-access/file-saver';

type Format = 'combo' | 'xlsx' | 'pdf';

type Preset = 'all' | 'thisMonth' | 'lastMonth' | 'thisYear' | 'custom';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface FormatCard {
  readonly value: Format;
  readonly label: TranslationKey;
  readonly hint: TranslationKey;
  readonly icon: string;
  readonly iconBg: string;
}

interface PresetChip {
  readonly value: Exclude<Preset, 'custom'>;
  readonly label: TranslationKey;
}

@Component({
  selector: 'app-export-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  templateUrl: './export-page.html',
})
export class ExportPage {
  private readonly api = inject(ExportApi);
  private readonly saver = inject(FileSaver);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  protected readonly format = signal<Format>('combo');
  protected readonly includeImages = signal(true);

  protected readonly preset = signal<Preset>('all');
  protected readonly customFrom = signal('');
  protected readonly customTo = signal('');

  protected readonly busy = signal(false);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly done = signal<TranslationKey | null>(null);

  protected readonly formats: readonly FormatCard[] = [
    {
      value: 'combo',
      label: 'export.formatCombo',
      hint: 'export.formatComboHint',
      icon: '📄',
      iconBg: 'bg-green-50',
    },
    {
      value: 'xlsx',
      label: 'export.formatXlsx',
      hint: 'export.formatXlsxHint',
      icon: '📊',
      iconBg: 'bg-blue-50',
    },
    {
      value: 'pdf',
      label: 'export.formatPdf',
      hint: 'export.formatPdfHint',
      icon: '📕',
      iconBg: 'bg-red-50',
    },
  ];

  protected readonly presets: readonly PresetChip[] = [
    { value: 'all', label: 'export.presetAll' },
    { value: 'thisMonth', label: 'export.presetThisMonth' },
    { value: 'lastMonth', label: 'export.presetLastMonth' },
    { value: 'thisYear', label: 'export.presetThisYear' },
  ];

  protected readonly usesPeriod = computed(() => this.format() === 'pdf');

  protected readonly periodValid = computed(() => {
    const from = this.customFrom();
    const to = this.customTo();
    return (!from && !to) || (!!from && !!to && from <= to);
  });

  protected readonly canExport = computed(
    () => !this.busy() && (!this.usesPeriod() || this.periodValid()),
  );

  protected choose(format: Format): void {
    this.format.set(format);
    this.failed.set(null);
    this.done.set(null);
  }

  protected choosePreset(preset: Exclude<Preset, 'custom'>): void {
    const now = new Date();
    const y = now.getFullYear();
    const m = now.getMonth();
    const dates = {
      all: ['', ''],
      thisMonth: [iso(y, m, 1), iso(y, m + 1, 0)],
      lastMonth: [iso(y, m - 1, 1), iso(y, m, 0)],
      thisYear: [iso(y, 0, 1), iso(y, 11, 31)],
    };
    const [from, to] = dates[preset];
    this.customFrom.set(from);
    this.customTo.set(to);
    this.preset.set(preset);
    this.done.set(null);
    this.failed.set(null);
  }

  protected setCustomFrom(value: string): void {
    this.customFrom.set(value);
    this.customPeriodChanged();
  }

  protected setCustomTo(value: string): void {
    this.customTo.set(value);
    this.customPeriodChanged();
  }

  private customPeriodChanged(): void {
    this.preset.set(this.customFrom() || this.customTo() ? 'custom' : 'all');
    this.done.set(null);
    this.failed.set(null);
  }

  protected run(): void {
    if (!this.canExport()) {
      return;
    }

    this.failed.set(null);
    this.done.set(null);
    this.busy.set(true);

    if (this.format() === 'xlsx') {
      this.deliver([this.api.xlsx()], 'export.done');
      return;
    }

    if (this.format() === 'pdf') {
      this.deliver([this.api.pdf(this.period())], 'export.done');
      return;
    }

    if (this.includeImages()) {
      this.deliver([this.api.csv(), this.api.archive()], 'export.doneCombo');
      return;
    }

    this.deliver([this.api.csv()], 'export.done');
  }

  private period(): ReportPeriod {
    return this.preset() === 'all' ? {} : { from: this.customFrom(), to: this.customTo() };
  }

  private deliver(requests: readonly Observable<DownloadedFile>[], success: TranslationKey): void {
    forkJoin(requests)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (files) => {
          for (const file of files) {
            this.saver.save(file);
          }

          this.busy.set(false);
          this.done.set(success);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.failed.set(failureOf(error));
        },
      });
  }
}

function iso(year: number, monthIndex: number, day: number): string {
  const date = new Date(year, monthIndex, day);
  const pad = (n: number): string => String(n).padStart(2, '0');

  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
