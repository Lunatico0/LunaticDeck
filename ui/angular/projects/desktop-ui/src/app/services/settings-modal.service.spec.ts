import { Component, provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { SettingsModalService } from './settings-modal.service';

@Component({ standalone: true, template: '' })
class BlankComponent {}

describe('SettingsModalService', () => {
  let service: SettingsModalService;
  let router: Router;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          { path: 'deck', component: BlankComponent },
          { path: 'devices', component: BlankComponent },
          { path: 'settings', component: BlankComponent },
          { path: 'settings/:category', component: BlankComponent },
        ]),
      ],
    });
    service = TestBed.inject(SettingsModalService);
    router = TestBed.inject(Router);
    await router.navigateByUrl('/deck');
  });

  it('opens the Settings overview when no category is given', async () => {
    service.open();
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/settings');
    expect(service.detailCategory()).toBeNull();
  });

  it('has no detail category on the Settings overview', async () => {
    await router.navigateByUrl('/settings');

    expect(service.isSettingsRoute()).toBeTrue();
    expect(service.detailCategory()).toBeNull();
  });

  it('has the category of the URL as its detail category', async () => {
    await router.navigateByUrl('/settings/adb');

    expect(service.detailCategory()).toBe('adb');
  });

  it('has no detail category for an unknown category in the URL', async () => {
    await router.navigateByUrl('/settings/nope');

    expect(service.detailCategory()).toBeNull();
  });

  it('has no detail category outside Settings', () => {
    expect(service.detailCategory()).toBeNull();
  });

  it('opens a category as its own URL', async () => {
    service.open('network');
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/settings/network');
    expect(service.activeCategory()).toBe('network');
    expect(service.isSettingsRoute()).toBeTrue();
  });

  it('sends devices to its own page, outside Settings', async () => {
    service.open('devices');
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/devices');
    expect(service.isSettingsRoute()).toBeFalse();
  });

  it('changes category with setCategory', async () => {
    service.open('network');
    await new Promise(resolve => setTimeout(resolve));
    service.setCategory('security');
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/settings/security');
    expect(service.activeCategory()).toBe('security');
  });

  it('falls back to appearance for an unknown category in the URL', async () => {
    await router.navigateByUrl('/settings/nope');

    expect(service.activeCategory()).toBe('appearance');
    expect(service.isSettingsRoute()).toBeTrue();
  });

  it('is not on a settings route outside /settings', () => {
    expect(service.isSettingsRoute()).toBeFalse();
  });

  it('closes back to the deck when it is on a settings route', async () => {
    await router.navigateByUrl('/settings/network');

    service.close();
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/deck');
  });

  it('does not navigate on close when Settings is not the current page', async () => {
    await router.navigateByUrl('/devices');
    const navigate = spyOn(router, 'navigateByUrl').and.callThrough();

    service.close();
    await new Promise(resolve => setTimeout(resolve));

    expect(navigate).not.toHaveBeenCalled();
    expect(router.url).toBe('/devices');
  });
});
