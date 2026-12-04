import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { ApiService } from '@shared';
import { InstalledAppsService } from './installed-apps.service';

describe('InstalledAppsService', () => {
  let service: InstalledAppsService;
  let api: jasmine.SpyObj<ApiService>;

  beforeEach(() => {
    api = jasmine.createSpyObj<ApiService>('ApiService',
      ['getInstalledApps', 'getInstalledAppIconUrl', 'importInstalledAppIcon']);

    TestBed.configureTestingModule({
      providers: [provideZonelessChangeDetection(), { provide: ApiService, useValue: api }],
    });
    service = TestBed.inject(InstalledAppsService);
  });

  it('lists the installed apps through the authenticated api client', async () => {
    const apps = [{ id: 'a1', name: 'Spotify', fileName: 'Spotify.exe' }];
    api.getInstalledApps.and.resolveTo(apps);

    expect(await service.list()).toEqual(apps);
  });

  it('rejects when the host answers with an error, so the dialog can offer a retry', async () => {
    api.getInstalledApps.and.rejectWith(new Error('boom'));

    await expectAsync(service.list()).toBeRejected();
  });

  it('builds the icon url of an app through the api client', () => {
    api.getInstalledAppIconUrl.and.returnValue('http://host:1234/api/installed-apps/a%20b/icon');

    expect(service.iconUrl('a b')).toBe('http://host:1234/api/installed-apps/a%20b/icon');
    expect(api.getInstalledAppIconUrl).toHaveBeenCalledWith('a b');
  });

  it('imports the icon of an app and returns the iconId', async () => {
    api.importInstalledAppIcon.and.resolveTo({ iconId: 'icon-9' });

    expect(await service.importIcon('a1')).toBe('icon-9');
    expect(api.importInstalledAppIcon).toHaveBeenCalledWith('a1');
  });

  it('rejects an import that answers without an iconId', async () => {
    api.importInstalledAppIcon.and.resolveTo({ iconId: '' });

    await expectAsync(service.importIcon('a1')).toBeRejected();
  });
});
