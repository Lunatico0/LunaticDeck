import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslatePipe } from '@shared';
import { DevicesSettingsComponent } from '../../shell/settings-modal/sections/devices-settings.component';
import { PairPhoneDialogComponent } from './pair-phone-dialog/pair-phone-dialog.component';

/** The devices list on its own page, with the dialog that pairs a new phone. */
@Component({
  selector: 'app-devices-page',
  standalone: true,
  imports: [DevicesSettingsComponent, PairPhoneDialogComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './devices-page.component.html',
  styleUrls: ['./devices-page.component.scss'],
})
export class DevicesPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly pairing = signal(false);

  constructor() {
    // `/devices?pair=1` (tray menu) opens the dialog once, then drops the parameter
    // so a reload or going back does not reopen it.
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      if (params.get('pair') !== '1') {
        return;
      }
      this.openPairing();
      void this.router.navigate([], {
        relativeTo: this.route,
        queryParams: { pair: null },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    });
  }

  protected openPairing(): void {
    this.pairing.set(true);
  }

  protected closePairing(): void {
    this.pairing.set(false);
  }
}
