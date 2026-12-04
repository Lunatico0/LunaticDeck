import { ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, HostListener, Output, computed, effect, inject, signal, untracked } from '@angular/core';
import { CdkTrapFocus } from '@angular/cdk/a11y';
import { PairingCodeResponse } from '@macro-deck/runtime';
import { ApiService, TranslatePipe } from '@shared';
import { DeviceService } from '../../../../services/device.service';

type PairState = 'loading' | 'ready' | 'expired' | 'failed';

let nextHeadingId = 0;

/**
 * The pairing dialog: asks the host for a fresh code, shows it with the time it has left and closes
 * itself when a phone shows up in the list. Whoever shows it decides when it is gone and where the
 * focus goes afterwards.
 */
@Component({
  selector: 'app-pair-phone-dialog',
  standalone: true,
  imports: [CdkTrapFocus, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pair-phone-dialog.component.html',
  styleUrls: ['./pair-phone-dialog.component.scss'],
})
export class PairPhoneDialogComponent {
  private readonly api = inject(ApiService);
  private readonly deviceService = inject(DeviceService);

  @Output() closed = new EventEmitter<void>();

  protected readonly headingId = `pair-phone-heading-${nextHeadingId++}`;
  protected readonly state = signal<PairState>('loading');
  private readonly pairing = signal<PairingCodeResponse | null>(null);
  private readonly now = signal(Date.now());
  private timer: ReturnType<typeof setInterval> | null = null;
  private generation = 0;
  private readonly knownDeviceIds = new Set(this.deviceService.devices().map(device => device.id));

  protected readonly groups = computed(() => {
    const code = this.pairing()?.code;
    return code ? [code.slice(0, 3), code.slice(3)] : [];
  });

  protected readonly remaining = computed(() => {
    const seconds = this.remainingSeconds();
    return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
  });

  constructor() {
    effect(() => {
      const arrived = this.deviceService.devices().some(device => !device.providerId && !this.knownDeviceIds.has(device.id));
      if (arrived) {
        untracked(() => this.closed.emit());
      }
    });
    inject(DestroyRef).onDestroy(() => {
      this.generation++;
      this.stopTimer();
    });
    void this.generate();
  }

  protected async generate(): Promise<void> {
    this.stopTimer();
    const generation = ++this.generation;
    this.state.set('loading');
    const code = await this.api.rotatePairingCode().catch(() => null);
    if (generation !== this.generation) {
      return;
    }
    if (!code) {
      this.pairing.set(null);
      this.state.set('failed');
      return;
    }
    this.pairing.set(code);
    this.now.set(Date.now());
    this.state.set('ready');
    this.startTimer();
  }

  // Escape closes only this dialog: it sits above everything else on the page.
  @HostListener('document:keydown.escape')
  protected onEscape(): void {
    this.closed.emit();
  }

  private remainingSeconds(): number {
    const expiresAt = this.pairing()?.expiresAt;
    return expiresAt ? Math.max(0, Math.ceil((Date.parse(expiresAt) - this.now()) / 1000)) : 0;
  }

  private startTimer(): void {
    this.timer = setInterval(() => {
      this.now.set(Date.now());
      if (this.remainingSeconds() <= 0) {
        this.stopTimer();
        this.state.set('expired');
      }
    }, 1000);
  }

  private stopTimer(): void {
    if (this.timer !== null) {
      clearInterval(this.timer);
      this.timer = null;
    }
  }
}
