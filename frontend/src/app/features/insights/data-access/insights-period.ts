import { HttpParams } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { TranslationService } from '../../../core/i18n/translation.service';

const STORAGE_KEY = 'kvitton.insights.month';
const MIN_MONTH = '1900-01';
export const presets = [
  'all',
  'current',
  'lastMonth',
  'threeMonths',
  'thisYear',
  'lastYear',
] as const;
export type Preset = (typeof presets)[number];
function today() {
  return new Date().toISOString().slice(0, 10);
}
function validDate(date: string) {
  return (
    /^\d{4}-\d{2}-\d{2}$/.test(date) &&
    date >= '1900-01-01' &&
    date <= today() &&
    Number.isFinite(Date.parse(date)) &&
    new Date(date).toISOString().startsWith(date)
  );
}
function validRange(value: string) {
  const [from, to, ...extra] = value.split(':');
  return !extra.length && validDate(from) && validDate(to) && from <= to;
}
function utcMonth(): string {
  return new Date().toISOString().slice(0, 7);
}
export function validInsightsMonth(month: string, current: string): boolean {
  return /^\d{4}-(0[1-9]|1[0-2])$/.test(month) && month >= MIN_MONTH && month <= current;
}

@Injectable({ providedIn: 'root' })
export class InsightsPeriod {
  private readonly translations = inject(TranslationService);
  readonly current = signal(utcMonth());
  readonly selected = signal<string | null>(this.restore());
  readonly isAll = computed(() => this.selected() === 'all');
  readonly isMonth = computed(
    () => this.selected() === null || validInsightsMonth(this.selected()!, this.current()),
  );
  readonly month = computed(() =>
    this.isMonth() ? (this.selected() ?? this.current()) : this.current(),
  );
  readonly today = today;
  choose(preset: Preset) {
    if (preset === 'current') return this.reset();
    if (preset === 'lastMonth') {
      const date = new Date(this.current() + '-01');
      date.setUTCMonth(date.getUTCMonth() - 1);
      this.select(date.toISOString().slice(0, 7));
      return;
    }
    this.selected.set(preset);
    this.persist(preset);
  }
  custom(from: string, to: string) {
    const key = from + ':' + to;
    if (!validRange(key)) return false;
    this.selected.set(key);
    this.persist(key);
    return true;
  }
  readonly year = computed(() => Number(this.month().slice(0, 4)));
  readonly monthNumber = computed(() => Number(this.month().slice(5, 7)));
  readonly isCurrent = computed(() => this.isMonth() && this.month() === this.current());
  readonly canPrevious = computed(() => this.month() > MIN_MONTH);
  readonly canNext = computed(() => this.month() < this.current());
  readonly label = computed(() => {
    const language = this.translations.language();
    const selected = this.selected();
    if (
      selected === 'all' ||
      selected === 'threeMonths' ||
      selected === 'thisYear' ||
      selected === 'lastYear'
    )
      return this.translations.t(`insightsPeriod.${selected}`);
    if (selected?.includes(':')) {
      const { from, to } = this.range();
      return new Intl.DateTimeFormat(language, {
        dateStyle: 'medium',
        timeZone: 'UTC',
      }).formatRange(new Date(from), new Date(to));
    }
    const label = new Intl.DateTimeFormat(language, {
      month: 'long',
      year: 'numeric',
      timeZone: 'UTC',
    }).format(new Date(`${this.month()}-01T12:00:00Z`));
    return label.charAt(0).toLocaleUpperCase(language) + label.slice(1);
  });

  select(month: string): boolean {
    if (!validInsightsMonth(month, this.current())) return false;
    const selected = month === this.current() ? null : month;
    if (selected === this.selected()) return true;
    this.selected.set(selected);
    this.persist(selected);
    return true;
  }

  shift(direction: -1 | 1): void {
    const index = this.year() * 12 + this.monthNumber() - 1 + direction;
    this.select(
      `${Math.floor(index / 12)
        .toString()
        .padStart(4, '0')}-${((index % 12) + 1).toString().padStart(2, '0')}`,
    );
  }

  reset(): void {
    this.current.set(utcMonth());
    this.selected.set(null);
    this.persist(null);
  }

  observeCurrent(from: string): void {
    if (typeof from !== 'string') return;
    const month = from.slice(0, 7);
    if (this.selected() === null && /^\d{4}-(0[1-9]|1[0-2])$/.test(month) && month >= MIN_MONTH)
      this.current.set(month);
  }

  range(): { from: string; to: string } {
    const selected = this.selected(),
      to = today();
    if (selected === 'all') return { from: '1900-01-01', to };
    if (selected === 'thisYear') return { from: this.year() + '-01-01', to };
    if (selected === 'lastYear')
      return { from: this.year() - 1 + '-01-01', to: this.year() - 1 + '-12-31' };
    if (selected === 'threeMonths') {
      const start = new Date(Date.UTC(this.year(), this.monthNumber() - 4, 1));
      const last = new Date(Date.UTC(this.year(), this.monthNumber() - 3, 0)).getUTCDate();
      start.setUTCDate(Math.min(last, Number(to.slice(-2))) + 1);
      return { from: start.toISOString().slice(0, 10), to };
    }
    if (selected?.includes(':')) {
      const [from, to] = selected.split(':');
      return { from, to };
    }
    const lastDay = new Date(Date.UTC(this.year(), this.monthNumber(), 0)).getUTCDate();
    return {
      from: `${this.month()}-01`,
      to: `${this.month()}-${lastDay.toString().padStart(2, '0')}`,
    };
  }

  params(always = false): HttpParams {
    if (!always && this.selected() === null) return new HttpParams();
    const range = this.range();
    return new HttpParams().set('from', range.from).set('to', range.to);
  }

  private restore(): string | null {
    try {
      const value = sessionStorage.getItem(STORAGE_KEY);
      if (value === 'current') return null;
      if (
        value &&
        (validInsightsMonth(value, utcMonth()) ||
          validRange(value) ||
          value === 'threeMonths' ||
          value === 'thisYear' ||
          value === 'lastYear')
      )
        return value;
      return 'all';
    } catch {
      return 'all';
    }
  }
  private persist(value: string | null): void {
    try {
      sessionStorage.setItem(STORAGE_KEY, value ?? 'current');
    } catch {}
  }
}
