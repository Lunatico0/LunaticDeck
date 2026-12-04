import { BehaviorSubject, EMPTY, NEVER } from 'rxjs';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { NO_ERRORS_SCHEMA, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AppStrings } from '@macro-deck/runtime';
import { ApiService, LocalizationService } from '@shared';
import { DevicesPageComponent } from './devices-page.component';
import { DevicesSettingsComponent } from '../../shell/settings-modal/sections/devices-settings.component';
import { DeviceService } from '../../../services/device.service';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

describe('DevicesPageComponent', () => {
  let fixture: ComponentFixture<DevicesPageComponent>;
  let rotatePairingCode: jasmine.Spy;
  let setIntervalSpy: jasmine.Spy;
  let queryParams: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  let navigate: jasmine.Spy;

  function pairButton(): HTMLButtonElement {
    return fixture.nativeElement.querySelector('.devices-page__pair') as HTMLButtonElement;
  }

  async function settle(): Promise<void> {
    await new Promise<void>(resolve => setTimeout(resolve, 0));
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function openDialog(): Promise<void> {
    pairButton().focus();
    pairButton().click();
    await settle();
  }

  beforeEach(async () => {
    rotatePairingCode = jasmine.createSpy('rotatePairingCode').and.resolveTo({
      code: '482913',
      expiresAt: new Date(Date.now() + 15 * 60 * 1000).toISOString(),
    });
    setIntervalSpy = spyOn(window, 'setInterval').and.returnValue(7 as unknown as ReturnType<typeof setInterval>);
    spyOn(window, 'clearInterval');
    queryParams = new BehaviorSubject(convertToParamMap({}));
    navigate = jasmine.createSpy('navigate').and.resolveTo(true);

    await TestBed.configureTestingModule({
      imports: [DevicesPageComponent],
      providers: [
        provideZonelessChangeDetection(),
        { provide: ActivatedRoute, useValue: { queryParamMap: queryParams } },
        { provide: Router, useValue: { navigate, events: EMPTY, url: '/devices' } },
        ...provideLocalizationTesting(),
        { provide: ApiService, useValue: { rotatePairingCode, onNotification: () => NEVER } },
        { provide: DeviceService, useValue: { devices: signal([]), load: () => Promise.resolve() } },
      ],
    })
      .overrideComponent(DevicesPageComponent, {
        remove: { imports: [DevicesSettingsComponent] },
        add: { schemas: [NO_ERRORS_SCHEMA] },
      })
      .compileComponents();

    fixture = TestBed.createComponent(DevicesPageComponent);
    fixture.detectChanges();
  });

  it('titles the page with the Devices navigation label', () => {
    const title = fixture.nativeElement.querySelector('h1') as HTMLElement;

    expect(title.textContent?.trim())
      .toBe(TestBed.inject(LocalizationService).translateKey(AppStrings.Nav.Devices));
  });

  it('explains what the page lists under the title', () => {
    expect((fixture.nativeElement.querySelector('.devices-page__subtitle') as HTMLElement).textContent?.trim())
      .toBe('The phones and tablets that use this deck.');
  });

  it('hosts the devices list under the title', () => {
    expect(fixture.nativeElement.querySelector('app-devices-settings')).not.toBeNull();
  });

  it('offers a primary pair button in the header', () => {
    expect(pairButton().textContent?.trim()).toBe('Pair phone');
    expect(pairButton().type).toBe('button');
  });

  it('opens nothing and runs no timer while the dialog is closed', () => {
    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
    expect(rotatePairingCode).not.toHaveBeenCalled();
    expect(setIntervalSpy).not.toHaveBeenCalled();
  });

  it('opens the pairing dialog from the header button', async () => {
    await openDialog();

    const dialog = fixture.nativeElement.querySelector('[role="dialog"]') as HTMLElement;
    expect(dialog).not.toBeNull();
    expect(dialog.querySelector('h2')?.textContent?.trim()).toBe('Pair phone');
    expect(rotatePairingCode).toHaveBeenCalledTimes(1);
  });

  it('opens the pairing dialog when the empty list asks for it', async () => {
    const list = fixture.nativeElement.querySelector('app-devices-settings') as HTMLElement;

    list.dispatchEvent(new CustomEvent('pairRequested'));
    await settle();

    expect(fixture.nativeElement.querySelector('[role="dialog"]')).not.toBeNull();
  });

  it('closes the dialog with Escape and gives the focus back to the button', async () => {
    await openDialog();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await settle();

    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(pairButton());
  });

  it('closes the dialog with its close button', async () => {
    await openDialog();

    (fixture.nativeElement.querySelector('.pair-close') as HTMLButtonElement).click();
    await settle();

    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
  });

  it('opens the pairing dialog when the URL carries pair=1 and clears the parameter', async () => {
    queryParams.next(convertToParamMap({ pair: '1' }));
    await settle();

    expect(fixture.nativeElement.querySelector('[role="dialog"]')).not.toBeNull();
    expect(navigate).toHaveBeenCalledTimes(1);
    const [commands, extras] = navigate.calls.mostRecent().args;
    expect(commands).toEqual([]);
    expect(extras.queryParams).toEqual({ pair: null });
    expect(extras.queryParamsHandling).toBe('merge');
    expect(extras.replaceUrl).toBeTrue();
  });

  it('opens nothing and leaves the URL alone without pair=1', async () => {
    queryParams.next(convertToParamMap({ other: '1' }));
    await settle();

    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('does not open a second dialog when pair=1 arrives with one already open', async () => {
    await openDialog();

    queryParams.next(convertToParamMap({ pair: '1' }));
    await settle();

    expect(fixture.nativeElement.querySelectorAll('[role="dialog"]').length).toBe(1);
    expect(rotatePairingCode).toHaveBeenCalledTimes(1);
  });
});
