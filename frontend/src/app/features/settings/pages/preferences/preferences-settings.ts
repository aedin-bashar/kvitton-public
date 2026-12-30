import { Location } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { LocationData } from '../../data-access/location-data';

@Component({
  selector: 'app-preferences-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './preferences-settings.html',
})
export class PreferencesSettings {
  private readonly location = inject(Location);
  private readonly locationData = inject(LocationData);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = inject(TranslationService).t;

  protected readonly confirming = signal(false);

  protected readonly clearing = signal(false);

  protected readonly cleared = signal<number | null>(null);

  protected readonly clearOutcome = computed<{ key: TranslationKey; count: number } | null>(() => {
    const count = this.cleared();

    if (count === null) {
      return null;
    }

    return count > 0
      ? { key: 'settingsPreferences.cleared', count }
      : { key: 'settingsPreferences.clearedNone', count: 0 };
  });

  protected readonly clearFailed = signal(false);

  protected back(): void {
    this.location.back();
  }

  protected askToClear(): void {
    this.confirming.set(true);
    this.cleared.set(null);
    this.clearFailed.set(false);
  }

  protected cancelClear(): void {
    this.confirming.set(false);
  }

  protected clearLocationData(): void {
    if (this.clearing()) {
      return;
    }

    this.clearing.set(true);
    this.clearFailed.set(false);

    this.locationData
      .clearAll()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ cleared }) => {
          this.clearing.set(false);
          this.confirming.set(false);
          this.cleared.set(cleared);
        },
        error: () => {
          this.clearing.set(false);
          this.clearFailed.set(true);
        },
      });
  }
}
