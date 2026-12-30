import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  viewChild,
  inject,
  output,
  signal,
} from '@angular/core';
import { TranslationService } from '../../../core/i18n/translation.service';
import { InsightsPeriod, presets, Preset } from '../data-access/insights-period';

@Component({
  host: { '(document:pointerdown)': 'dismiss($event)', '(document:focusin)': 'dismiss($event)' },
  selector: 'app-insights-month-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './insights-month-picker.html',
})
export class InsightsMonthPicker {
  private readonly picker = viewChild.required<ElementRef<HTMLDetailsElement>>('picker');
  protected dismiss(event: Event) {
    const details = this.picker().nativeElement;
    if (details.open && event.target instanceof Node && !details.contains(event.target))
      details.open = false;
  }
  protected readonly minEnd = signal('');
  readonly periodChange = output<void>();
  protected readonly period = inject(InsightsPeriod);
  protected readonly translations = inject(TranslationService);
  protected readonly t = this.translations.t;
  protected readonly presets = presets;
  protected readonly mode = signal<'menu' | 'custom' | 'month'>('menu');
  protected presetLabel(key: Preset) {
    return this.t(`insightsPeriod.${key}`);
  }
  protected choose(key: Preset, details: HTMLDetailsElement) {
    this.period.choose(key);
    this.close(details);
    this.periodChange.emit();
  }
  protected custom(event: Event, details: HTMLDetailsElement, from: string, to: string) {
    event.preventDefault();
    if (!this.period.custom(from, to)) return;
    this.close(details);
    this.periodChange.emit();
  }
  protected readonly draftYear = signal(this.period.year());
  protected readonly draftMonth = signal(this.period.monthNumber());
  protected readonly invalid = signal(false);
  protected readonly months = Array.from({ length: 12 }, (_, index) => index + 1);
  protected monthLabel(month: number): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      month: 'long',
      timeZone: 'UTC',
    }).format(new Date(Date.UTC(2024, month - 1, 1)));
  }
  protected shift(direction: -1 | 1): void {
    this.period.shift(direction);
    this.periodChange.emit();
  }
  protected reset(): void {
    this.period.reset();
    this.periodChange.emit();
  }
  protected begin(): void {
    this.mode.set('menu');
    this.minEnd.set(this.period.isAll() ? this.period.current() + '-01' : this.period.range().from);
    this.draftYear.set(this.period.year());
    this.draftMonth.set(this.period.monthNumber());
    this.invalid.set(false);
  }
  protected close(details: HTMLDetailsElement): void {
    details.open = false;
    details.querySelector('summary')?.focus();
  }
  protected apply(event: Event, details: HTMLDetailsElement): void {
    event.preventDefault();
    const month = `${this.draftYear().toString().padStart(4, '0')}-${this.draftMonth().toString().padStart(2, '0')}`;
    if (!this.period.select(month)) {
      this.invalid.set(true);
      return;
    }
    this.close(details);
    this.periodChange.emit();
  }
}
