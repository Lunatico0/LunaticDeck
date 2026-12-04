import { CdkTrapFocus } from '@angular/cdk/a11y';
import { By } from '@angular/platform-browser';
import { NEVER } from 'rxjs';
import { WritableSignal, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Device, PairingCodeResponse } from '@macro-deck/runtime';
import { ApiService } from '@shared';
import { DeviceService } from '../../../../services/device.service';
import { PairPhoneDialogComponent } from './pair-phone-dialog.component';
import { provideLocalizationTesting } from '../../../../../testing/localization-test-support';

const NOW = Date.parse('2026-12-01T10:00:00Z');

function device(id: string, overrides: Partial<Device> = {}): Device {
  return {
    id,
    name: `Device ${id}`,
    nameIsCustom: false,
    clientType: 'web-client',
    formFactor: 'phone',
    online: true,
    connectionCount: 1,
    hasActiveSession: true,
    lastSeenAt: '2026-12-01T09:00:00Z',
    createdAt: '2026-12-01T09:00:00Z',
    ...overrides,
  };
}

function code(value: string, secondsLeft: number): PairingCodeResponse {
  return { code: value, expiresAt: new Date(NOW + secondsLeft * 1000).toISOString() };
}

describe('PairPhoneDialogComponent', () => {
  let api: jasmine.SpyObj<ApiService>;
  let devices: WritableSignal<Device[]>;
  let now: number;
  let tick: (() => void) | null;
  let setIntervalSpy: jasmine.Spy;
  let clearIntervalSpy: jasmine.Spy;
  let fixture: ComponentFixture<PairPhoneDialogComponent>;
  let closed: jasmine.Spy;

  function text(selector: string): string {
    return (fixture.nativeElement.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  }

  function groups(): (string | undefined)[] {
    return Array.from(fixture.nativeElement.querySelectorAll('.pair-code-group'))
      .map(el => (el as HTMLElement).textContent?.trim());
  }

  function oneSecondTimers(): number {
    return setIntervalSpy.calls.allArgs().filter(args => args[1] === 1000).length;
  }

  async function settle(): Promise<void> {
    await new Promise<void>(resolve => setTimeout(resolve, 0));
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function create(existing: Device[] = []): Promise<void> {
    devices = signal<Device[]>(existing);
    TestBed.configureTestingModule({
      imports: [PairPhoneDialogComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: ApiService, useValue: api },
        { provide: DeviceService, useValue: { devices, load: () => Promise.resolve() } },
      ],
    });
    fixture = TestBed.createComponent(PairPhoneDialogComponent);
    closed = jasmine.createSpy('closed');
    fixture.componentInstance.closed.subscribe(closed);
    fixture.detectChanges();
    await settle();
  }

  function advance(seconds: number): void {
    now += seconds * 1000;
    tick?.();
    fixture.detectChanges();
  }

  beforeEach(() => {
    now = NOW;
    tick = null;
    spyOn(Date, 'now').and.callFake(() => now);
    setIntervalSpy = spyOn(window, 'setInterval').and.callFake(((handler: () => void, delay?: number) => {
      if (delay === 1000) {
        tick = handler;
      }
      return 77 as unknown as ReturnType<typeof setInterval>;
    }) as typeof setInterval);
    clearIntervalSpy = spyOn(window, 'clearInterval');
    api = jasmine.createSpyObj<ApiService>('ApiService', ['rotatePairingCode', 'onNotification']);
    api.onNotification.and.returnValue(NEVER);
    api.rotatePairingCode.and.resolveTo(code('482913', 14 * 60 + 52));
  });

  it('mints a fresh code from the host and shows it as two groups of three digits', async () => {
    await create();

    expect(api.rotatePairingCode).toHaveBeenCalledTimes(1);
    expect(groups()).toEqual(['482', '913']);
  });

  it('is a labelled modal dialog with the heading and the instructions', async () => {
    await create();

    const dialog = fixture.nativeElement.querySelector('[role="dialog"]') as HTMLElement;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    const heading = fixture.nativeElement.querySelector('h2') as HTMLElement;
    expect(heading.id).not.toBe('');
    expect(dialog.getAttribute('aria-labelledby')).toBe(heading.id);
    expect(heading.textContent?.trim()).toBe('Pair phone');
    expect(text('.pair-help')).toBe('Open LunaticDeck on the phone, choose this PC and enter the code.');
  });

  it('counts down to the real expiry of the code, second by second', async () => {
    await create();

    expect(text('.pair-expiry')).toBe('Expires in 14:52');
    advance(1);
    expect(text('.pair-expiry')).toBe('Expires in 14:51');
    advance(60);
    expect(text('.pair-expiry')).toBe('Expires in 13:51');
  });

  it('uses the expiry the host sent, not a fixed length', async () => {
    api.rotatePairingCode.and.resolveTo(code('111222', 90));
    await create();

    expect(text('.pair-expiry')).toBe('Expires in 01:30');
  });

  it('waits for the phone with an icon and a word, not only a color', async () => {
    await create();

    const waiting = fixture.nativeElement.querySelector('.pair-waiting') as HTMLElement;
    expect(waiting.textContent?.trim()).toBe('Waiting for the phone');
    expect(waiting.querySelector('.icon')).not.toBeNull();
  });

  it('says the code expired and offers another one when the time is up', async () => {
    await create();

    advance(14 * 60 + 52);

    expect(text('.pair-expired')).toContain('The code expired');
    expect(fixture.nativeElement.querySelector('.pair-waiting')).toBeNull();
    expect(text('.pair-regenerate')).toBe('Generate another code');
    expect(clearIntervalSpy).toHaveBeenCalledWith(77);
  });

  it('generates another code and starts counting again', async () => {
    await create();
    advance(14 * 60 + 52);
    api.rotatePairingCode.and.resolveTo({ code: '135790', expiresAt: new Date(now + 15 * 60 * 1000).toISOString() });

    (fixture.nativeElement.querySelector('.pair-regenerate') as HTMLButtonElement).click();
    await settle();

    expect(api.rotatePairingCode).toHaveBeenCalledTimes(2);
    expect(fixture.nativeElement.querySelector('.pair-expired')).toBeNull();
    expect(text('.pair-expiry')).toBe('Expires in 15:00');
    expect(groups()).toEqual(['135', '790']);
    expect(oneSecondTimers()).toBe(2);
  });

  it('says it could not get a code and lets the user try again', async () => {
    api.rotatePairingCode.and.rejectWith(new Error('offline'));
    await create();

    expect(groups()).toEqual([]);
    expect(text('.pair-failed')).toBe('Could not generate a code. Try again.');
    expect(oneSecondTimers()).toBe(0);

    api.rotatePairingCode.and.resolveTo(code('482913', 600));
    (fixture.nativeElement.querySelector('.pair-regenerate') as HTMLButtonElement).click();
    await settle();

    expect(fixture.nativeElement.querySelector('.pair-failed')).toBeNull();
    expect(groups()).toEqual(['482', '913']);
  });

  it('closes itself when a new phone shows up in the list', async () => {
    await create([device('a')]);
    expect(closed).not.toHaveBeenCalled();

    devices.set([device('a'), device('b')]);
    fixture.detectChanges();

    expect(closed).toHaveBeenCalledTimes(1);
  });

  it('stays open for devices that were already listed and for provider devices', async () => {
    await create([device('a')]);

    devices.set([device('a', { online: false }), device('p', { clientType: 'provider', providerId: 'deck' })]);
    fixture.detectChanges();

    expect(closed).not.toHaveBeenCalled();
  });

  it('closes with the close button, which is named', async () => {
    await create();

    const button = fixture.nativeElement.querySelector('.pair-close') as HTMLButtonElement;
    expect(button.getAttribute('aria-label')).toBe('Close');
    button.click();

    expect(closed).toHaveBeenCalledTimes(1);
  });

  it('closes with Escape', async () => {
    await create();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(closed).toHaveBeenCalledTimes(1);
  });

  it('traps the focus inside the dialog', async () => {
    await create();

    const trap = fixture.debugElement.query(By.directive(CdkTrapFocus));
    expect(trap).not.toBeNull();
    expect(trap.nativeElement.getAttribute('role')).toBe('dialog');
    expect(trap.injector.get(CdkTrapFocus).enabled).toBeTrue();
  });

  it('clears its one-second timer when it goes away', async () => {
    await create();
    expect(tick).not.toBeNull();

    fixture.destroy();

    expect(clearIntervalSpy).toHaveBeenCalledWith(77);
  });

  it('ignores a code that arrives after it went away', async () => {
    let resolve!: (value: PairingCodeResponse) => void;
    api.rotatePairingCode.and.returnValue(new Promise<PairingCodeResponse>(r => { resolve = r; }));
    await create();

    fixture.destroy();
    resolve(code('482913', 600));
    await Promise.resolve();

    expect(oneSecondTimers()).toBe(0);
  });
});
