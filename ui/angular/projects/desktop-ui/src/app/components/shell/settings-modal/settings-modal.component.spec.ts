import { Component, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { EMPTY, Subject } from 'rxjs';
import { AppStrings, BackupSummary, DeveloperSettingsChangedEvent, LogEntryLevel } from '@macro-deck/runtime';
import { ApiService, LocalizationService, ToastService } from '@shared';
import { BackupService } from '../../../services/backup.service';
import { SettingsModalService } from '../../../services/settings-modal.service';
import { UpdateService } from '../../../services/update.service';
import { SettingsModalComponent } from './settings-modal.component';
import { provideColorPaletteTesting } from '../../../../testing/color-palette-test-support';

const TLS_DEFAULTS = {
  tlsEnabled: false,
  tlsMode: 'Additional' as const,
  tlsHttpsPort: 8443,
  defaultTlsHttpsPort: 8443,
  activeTlsEnabled: false,
  activeTlsMode: 'Disabled' as const,
  activeTlsHttpsPort: null,
  tlsFailure: '',
  tlsRejection: '',
  tlsCertificateConfigured: false,
  tlsCertificateSource: null,
  tlsCertificateSubject: null,
  tlsCertificateFingerprint: null,
  tlsCertificateNotBefore: null,
  tlsCertificateNotAfter: null,
  tlsCertificateExpired: false,
  tlsCertificateNotYetValid: false,
  tlsCertificateIssuedByAuthority: false,
  tlsAuthorityConfigured: false,
  tlsAuthoritySubject: null,
  tlsAuthorityFingerprint: null,
  tlsAuthorityNotBefore: null,
  tlsAuthorityNotAfter: null,
  discoveryEnabled: true,
  reverseProxyTrusted: false,
};

const ENGLISH_SETTINGS_LABELS: Record<string, string> = {
  'macrodeck:Settings.General': 'General',
  'macrodeck:Settings.Appearance': 'Appearance',
  'macrodeck:Settings.Startup': 'Startup',
  'macrodeck:Settings.Language': 'Language',
  'macrodeck:Settings.Connectivity': 'Connectivity',
  'macrodeck:Settings.Network': 'Network',
  'macrodeck:Settings.Devices': 'Devices',
  'macrodeck:Settings.PrivacyAndSecurity': 'Privacy & Security',
  'macrodeck:Settings.Security': 'Security',
  'macrodeck:Settings.BackupAndData': 'Backup & Data',
  'macrodeck:Settings.Backups': 'Backups',
  'macrodeck:Settings.Advanced': 'Advanced',
  'macrodeck:Settings.Adb': 'ADB',
  'macrodeck:Settings.Logging': 'Logging',
  'macrodeck:Settings.Developer': 'Developer',
  'macrodeck:Settings.About': 'About',
  'macrodeck.app:Settings.Page.Back': 'Volver a Ajustes',
  'macrodeck.app:Settings.Page.MoreOptions': 'Más opciones',
  'macrodeck.app:Settings.Page.DevToolsLabel': 'Mostrar herramientas de desarrollo',
};

@Component({ standalone: true, template: '' })
class BlankPageComponent {}

const SETTINGS_ROUTES = [
  { path: 'deck', component: BlankPageComponent },
  { path: 'settings', component: BlankPageComponent },
  { path: 'settings/:category', component: BlankPageComponent },
];

/** Lets the router finish the navigation a category change started. */
async function navigated(): Promise<void> {
  await new Promise(resolve => setTimeout(resolve));
}

describe('SettingsModalComponent', () => {
  let fixture: ComponentFixture<SettingsModalComponent>;
  let component: SettingsModalComponent;
  let service: SettingsModalService;
  let api: jasmine.SpyObj<ApiService>;

  beforeEach(async () => {
    localStorage.setItem('md.localization.translations', JSON.stringify(ENGLISH_SETTINGS_LABELS));

    api = jasmine.createSpyObj<ApiService>('ApiService', [
      'getAppearanceSettings',
      'updateAppearanceSettings',
      'getLoggingSettings',
      'updateLoggingSettings',
      'getNetworkSettings',
      'restartApplication',
      'onNotification',
      'getDeveloperSettings',
      'getWebClientTargets',
      'onAdbStateChanged',
      'updateDeveloperSettings',
      'getBackups',
      'getBackupSettings',
      'getBackupRecoveryKeyState',
      'getBackupStatus',
      'getLocalization',
      'updateLocalizationSettings',
      'getMigrationSources',
      'getAutostartSettings',
      'updateAutostartSettings',
      'getConnectionInfo',
      'updateNetworkSettings',
      'createBackup',
    ]);
    // DeveloperModeService reads this in a constructor effect, so every category in the modal
    // needs it - createSpyObj only stubs methods, never signal-valued properties.
    Object.defineProperty(api, 'connectionStateSignal', { value: signal('disconnected') });
    api.onNotification.and.returnValue(EMPTY);
    api.onAdbStateChanged.and.returnValue(EMPTY);
    api.getWebClientTargets.and.resolveTo([]);
    api.getBackups.and.resolveTo({ backups: [], retentionKeepLatest: 7 });
    api.getBackupSettings.and.resolveTo({
      scheduleFrequency: 'off',
      scheduleTimeOfDay: '03:00',
      scheduleDayOfWeek: 'Sunday',
      scheduleDayOfMonth: 1,
      retentionPolicy: 'keep-latest',
      retentionKeepLatest: 7,
      beforeHostUpdate: false,
      beforePluginUpdate: false,
      preUpdateBackupSupported: true,
      minimumRetentionCount: 1,
      maximumRetentionCount: 100,
    });
    api.getBackupRecoveryKeyState.and.resolveTo({ availability: 'None' });
    api.getBackupStatus.and.resolveTo({
      kind: 'Create', stage: 'Idle', trigger: 'Manual', updatedAt: '2026-08-18T00:00:00Z',
    });
    api.getAppearanceSettings.and.resolveTo({ themeMode: 'dark', accentColor: '#2196F3' });
    api.updateAppearanceSettings.and.resolveTo({ themeMode: 'dark', accentColor: '#2196F3' });
    const loggingSettings = {
      minimumLevel: LogEntryLevel.Information,
      defaultMinimumLevel: LogEntryLevel.Information,
    };
    api.getNetworkSettings.and.resolveTo({
      publicPort: 9100,
      defaultPublicPort: 8193,
      activePublicPort: 8193,
      overriddenByEnvironment: false,
      configuredPortIgnored: false,
      publicListenerUnavailable: false,
      restartRequired: true,
      restartSupported: true,
      restartUnsupportedReason: null,
      minimumPublicPort: 1024,
      maximumPublicPort: 65535,
      ...TLS_DEFAULTS,
    });
    api.restartApplication.and.resolveTo({ success: true, supported: true, error: null });
    api.getLoggingSettings.and.resolveTo(loggingSettings);
    api.updateLoggingSettings.and.resolveTo(loggingSettings);
    api.getDeveloperSettings.and.resolveTo({ enabled: false });
    api.updateDeveloperSettings.and.resolveTo({ enabled: false });
    api.getLocalization.and.resolveTo({
      culture: 'en', fallbackCulture: 'en', translations: {}, availableCultures: ['en'], followSystem: false,
    });
    api.updateLocalizationSettings.and.resolveTo({
      success: true, error: null, culture: 'en', fallbackCulture: 'en', followSystem: false,
    });
    api.getMigrationSources.and.resolveTo({ sources: [] });
    api.getAutostartSettings.and.resolveTo({ supported: true, enabled: false, openMinimized: false });
    api.updateAutostartSettings.and.resolveTo({ success: true, error: null, supported: true, enabled: true, openMinimized: false });
    api.getConnectionInfo.and.resolveTo({
      instanceName: 'PC',
      endpoints: [{ address: '192.168.1.20', port: 8193, ssl: false }],
      publicListenerUnavailable: false,
      version: '1.0.0',
    });
    api.createBackup.and.resolveTo({ success: true } as never);

    await TestBed.configureTestingModule({
      imports: [SettingsModalComponent],
      providers: [provideZonelessChangeDetection(), provideRouter(SETTINGS_ROUTES), ...provideColorPaletteTesting(), { provide: ApiService, useValue: api }],
    }).compileComponents();

    service = TestBed.inject(SettingsModalService);
    await TestBed.inject(Router).navigateByUrl('/settings');

    fixture = TestBed.createComponent(SettingsModalComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });


  afterEach(() => localStorage.clear());

  const el = (): HTMLElement => fixture.nativeElement;

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function goTo(url: string): Promise<void> {
    await TestBed.inject(Router).navigateByUrl(url);
    await settle();
  }

  async function recreate(url: string, developerMode = false): Promise<void> {
    api.getDeveloperSettings.and.resolveTo({ enabled: developerMode });
    TestBed.resetTestingModule();
    await TestBed.configureTestingModule({
      imports: [SettingsModalComponent],
      providers: [provideZonelessChangeDetection(), provideRouter(SETTINGS_ROUTES), ...provideColorPaletteTesting(), { provide: ApiService, useValue: api }],
    }).compileComponents();
    service = TestBed.inject(SettingsModalService);
    await TestBed.inject(Router).navigateByUrl(url);
    fixture = TestBed.createComponent(SettingsModalComponent);
    component = fixture.componentInstance;
    await settle();
  }

  async function openAdvanced(): Promise<void> {
    el().querySelector<HTMLButtonElement>('.settings-advanced__toggle')!.click();
    await settle();
  }

  describe('overview', () => {
    it('shows the overview at /settings and no detail', async () => {
      await settle();

      expect(el().querySelector('.settings-page__overview')).toBeTruthy();
      expect(el().querySelector('.settings-page__detail')).toBeNull();
      expect(el().querySelectorAll('.settings-card').length).toBe(4);
    });

    it('is a page, not a dialog, and has no rail', async () => {
      await settle();

      expect(el().querySelector('shared-modal')).toBeNull();
      expect(el().querySelector('.settings-modal__rail')).toBeNull();
      expect(el().querySelector('shared-settings-nav')).toBeNull();
      expect(el().querySelector('.settings-modal__rail-toggle')).toBeNull();
    });

    it('opens the full category from each "More options" link', async () => {
      await settle();
      const categories = [...el().querySelectorAll<HTMLButtonElement>('.settings-card__more')]
        .map(link => link.dataset['category']);

      expect(categories).toEqual(['startup', 'network', 'about', 'backups']);

      for (const category of categories) {
        el().querySelector<HTMLButtonElement>(`.settings-card__more[data-category="${category}"]`)!.click();
        await navigated();
        expect(TestBed.inject(Router).url).toBe(`/settings/${category}`);
        await goTo('/settings');
      }
    });

    it('starts the Avanzado section folded and lists the categories when opened', async () => {
      await settle();
      const toggle = el().querySelector<HTMLButtonElement>('.settings-advanced__toggle')!;

      expect(toggle.getAttribute('aria-expanded')).toBe('false');
      expect(el().querySelectorAll('.settings-advanced__row').length).toBe(0);

      await openAdvanced();

      expect(toggle.getAttribute('aria-expanded')).toBe('true');
      expect([...el().querySelectorAll<HTMLElement>('.settings-advanced__row')].map(row => row.dataset['category']))
        .toEqual(['appearance', 'security', 'usb', 'license', 'ai-clients', 'adb', 'http', 'logging', 'developer', 'migration', 'about']);
    });

    it('opens a category from its Avanzado row', async () => {
      await settle();
      await openAdvanced();

      el().querySelector<HTMLButtonElement>('.settings-advanced__row[data-category="adb"]')!.click();
      await navigated();

      expect(TestBed.inject(Router).url).toBe('/settings/adb');
    });

    it('asks to confirm before the dev-tools switch turns developer mode on', async () => {
      await settle();
      await openAdvanced();
      api.updateDeveloperSettings.and.resolveTo({ enabled: true });

      el().querySelector<HTMLInputElement>('.settings-advanced__devtools input')!.click();
      await settle();

      expect(api.updateDeveloperSettings).not.toHaveBeenCalled();
      expect(el().querySelector('shared-confirmation-modal')).toBeTruthy();

      component.confirmDevTools();
      await settle();

      expect(api.updateDeveloperSettings).toHaveBeenCalledWith({ enabled: true });
    });

    it('turns developer mode off straight from the switch', async () => {
      api.updateDeveloperSettings.and.resolveTo({ enabled: false });
      await recreate('/settings', true);
      await openAdvanced();

      el().querySelector<HTMLInputElement>('.settings-advanced__devtools input')!.click();
      await settle();

      expect(api.updateDeveloperSettings).toHaveBeenCalledWith({ enabled: false });
    });

    it('turns autostart on from the General card', async () => {
      await settle();

      el().querySelector<HTMLInputElement>('.settings-card__autostart input')!.click();
      await settle();

      expect(api.updateAutostartSettings).toHaveBeenCalledWith({ enabled: true, openMinimized: false });
    });

    it('shows the address and the port of the network', async () => {
      await settle();

      expect(el().textContent).toContain('192.168.1.20');
      expect(el().textContent).toContain('8193');
    });
  });

  describe('detail', () => {
    it('shows the detail of /settings/adb with the back button', async () => {
      await goTo('/settings/adb');

      expect(el().querySelector('.settings-page__overview')).toBeNull();
      expect(el().querySelector('app-adb-settings')).toBeTruthy();
      expect(el().querySelector('.settings-page__back')?.textContent).toContain('Volver a Ajustes');
    });

    it('goes back to the overview', async () => {
      await goTo('/settings/adb');

      el().querySelector<HTMLButtonElement>('.settings-page__back')!.click();
      await navigated();
      await settle();

      expect(TestBed.inject(Router).url).toBe('/settings');
      expect(el().querySelector('.settings-page__overview')).toBeTruthy();
    });

    it('shows the title of the category and follows the URL', async () => {
      await goTo('/settings/logging');

      expect(el().querySelector('.settings-page__title')?.textContent).toContain('Logging');
      expect(el().querySelector('app-logging-settings')).toBeTruthy();
    });

    it('renders the backups section deferred', async () => {
      await goTo('/settings/backups');
      await settle();

      expect(el().querySelector('app-backups-settings')).toBeTruthy();
    });

    it('renders the migration, language and developer sections', async () => {
      await goTo('/settings/migration');
      expect(el().querySelector('app-migration-settings')).toBeTruthy();
      await goTo('/settings/language');
      expect(el().querySelector('app-language-settings')).toBeTruthy();
      await goTo('/settings/developer');
      expect(el().querySelector('app-developer-settings')).toBeTruthy();
    });

    it('does not render Devices, which has its own page', async () => {
      await goTo('/settings/appearance');

      expect(el().querySelector('app-devices-settings')).toBeNull();
    });
  });

  describe('restart notice', () => {
    it('shows the pending port restart in the overview and in a detail', async () => {
      await settle();
      const banner = (): HTMLElement | null => el().querySelector('.settings-modal__restart');

      expect(banner()?.textContent).toContain('9100');

      await goTo('/settings/adb');
      expect(banner()?.textContent).toContain('9100');

      banner()!.querySelector<HTMLButtonElement>('shared-button button')!.click();
      await settle();
      expect(api.restartApplication).toHaveBeenCalledTimes(1);
    });

    it('explains instead of offering a restart the host cannot perform', async () => {
      api.getNetworkSettings.and.resolveTo({
        publicPort: 9100,
        defaultPublicPort: 8193,
        activePublicPort: 8193,
        overriddenByEnvironment: false,
        configuredPortIgnored: false,
        publicListenerUnavailable: false,
        restartRequired: true,
        restartSupported: false,
        restartUnsupportedReason: 'Restarting is only available in the installed desktop app',
        minimumPublicPort: 1024,
        maximumPublicPort: 65535,
        ...TLS_DEFAULTS,
      });
      const standalone = TestBed.createComponent(SettingsModalComponent);
      standalone.detectChanges();
      await standalone.whenStable();
      standalone.detectChanges();

      const banner = standalone.nativeElement.querySelector('.settings-modal__restart');
      expect(banner.textContent).toContain('only available in the installed desktop app');
      expect(banner.querySelector('shared-button')).toBeNull();
    });
  });

  describe('export backup', () => {
    let backups: BackupService;
    let toast: jasmine.Spy;
    const created = { id: 'b1', name: 'Backup b1' } as BackupSummary;

    beforeEach(() => {
      backups = TestBed.inject(BackupService);
      toast = spyOn(TestBed.inject(ToastService), 'show');
      spyOn(backups, 'createBackup').and.resolveTo({ ok: true, backup: created });
      spyOn(backups, 'downloadBackup').and.resolveTo({ status: 'canceled' });
    });

    it('creates the backup and then offers it for saving', async () => {
      await component.exportBackup();

      expect(backups.createBackup).toHaveBeenCalledTimes(1);
      expect(backups.downloadBackup).toHaveBeenCalledOnceWith(created);
    });

    it('shows the host error and does not download when the create fails', async () => {
      (backups.createBackup as jasmine.Spy).and.resolveTo({ ok: false, error: 'Disk full' });

      await component.exportBackup();

      expect(toast).toHaveBeenCalledOnceWith('Disk full', { variant: 'error' });
      expect(backups.downloadBackup).not.toHaveBeenCalled();
    });

    it('shows nothing and does not download when the create is cancelled', async () => {
      (backups.createBackup as jasmine.Spy).and.resolveTo({ ok: false, error: 'Cancelled', cancelled: true });

      await component.exportBackup();

      expect(toast).not.toHaveBeenCalled();
      expect(backups.downloadBackup).not.toHaveBeenCalled();
    });

    it('shows an error when the host reports success without the backup', async () => {
      (backups.createBackup as jasmine.Spy).and.resolveTo({ ok: true });

      await component.exportBackup();

      expect(toast).toHaveBeenCalledTimes(1);
      expect(toast.calls.mostRecent().args[1]).toEqual({ variant: 'error' });
      expect(backups.downloadBackup).not.toHaveBeenCalled();
    });

    it('shows the save error when the download fails', async () => {
      (backups.downloadBackup as jasmine.Spy).and.resolveTo({ status: 'error', message: 'Could not write' });

      await component.exportBackup();

      expect(toast).toHaveBeenCalledOnceWith('Could not write', { variant: 'error' });
    });

    it('confirms with the saved path', async () => {
      (backups.downloadBackup as jasmine.Spy).and.resolveTo({ status: 'saved', path: '/tmp/b1.macroDeckBackup' });

      await component.exportBackup();

      expect(toast).toHaveBeenCalledTimes(1);
      expect(toast.calls.mostRecent().args[1]).toEqual({ detail: '/tmp/b1.macroDeckBackup', variant: 'success' });
    });

    it('says nothing when the save dialog is cancelled or no path is known', async () => {
      await component.exportBackup();
      (backups.downloadBackup as jasmine.Spy).and.resolveTo({ status: 'saved' });
      await component.exportBackup();

      expect(toast).not.toHaveBeenCalled();
    });

    it('stays busy through the download and is free afterwards', async () => {
      let finish!: (value: { status: 'canceled' }) => void;
      (backups.downloadBackup as jasmine.Spy).and.returnValue(new Promise(resolve => { finish = resolve; }));

      const running = component.exportBackup();
      await Promise.resolve();
      await Promise.resolve();
      expect(component.exportBusy()).toBeTrue();

      finish({ status: 'canceled' });
      await running;
      expect(component.exportBusy()).toBeFalse();
    });
  });

  describe('Experiments', () => {
    let developerModeChanged: Subject<DeveloperSettingsChangedEvent>;

    function advancedCategories(): (string | undefined)[] {
      return [...el().querySelectorAll<HTMLElement>('.settings-advanced__row')].map(row => row.dataset['category']);
    }

    beforeEach(() => {
      developerModeChanged = new Subject<DeveloperSettingsChangedEvent>();
      api.onNotification.and.callFake(((name: string) =>
        name === 'DeveloperSettingsChangedEvent' ? developerModeChanged.asObservable() : EMPTY) as never);
    });

    it('is hidden from Avanzado while developer mode is off', async () => {
      await recreate('/settings', false);
      await openAdvanced();

      expect(advancedCategories()).not.toContain('experiments');
    });

    it('is listed last in Avanzado while developer mode is on', async () => {
      await recreate('/settings', true);
      await openAdvanced();

      expect(advancedCategories().at(-1)).toBe('experiments');
    });

    it('leaves the Experiments detail for Developer when developer mode is turned off', async () => {
      await recreate('/settings', true);
      await goTo('/settings/experiments');
      expect(el().querySelector('app-experiments-settings')).toBeTruthy();

      developerModeChanged.next({ enabled: false });
      await settle();
      await navigated();
      await settle();

      expect(service.activeCategory()).toBe('developer');
      expect(el().querySelector('app-experiments-settings')).toBeFalsy();
    });
  });

  describe('a save that fails', () => {
    let toast: jasmine.Spy;
    const message = (key: string): string => TestBed.inject(LocalizationService).translateKey(key);
    const refused = { success: false, error: 'refused', supported: true, enabled: false, openMinimized: false };

    beforeEach(async () => {
      await settle();
      toast = spyOn(TestBed.inject(ToastService), 'show');
    });

    it('tells the user when the language could not be changed and keeps the real one', async () => {
      api.updateLocalizationSettings.and.resolveTo({
        success: false, error: 'refused', culture: 'en', fallbackCulture: 'en', followSystem: false,
      });

      await component.selectLanguage('es');

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Language.ChangeFailed), { variant: 'error' });
      expect(component.language()).toBe('en');
    });

    it('tells the user when autostart could not be saved and puts the switch back', async () => {
      api.updateAutostartSettings.and.rejectWith(new Error('offline'));

      el().querySelector<HTMLInputElement>('.settings-card__autostart input')!.click();
      await settle();

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Startup.SaveFailed), { variant: 'error' });
      expect(component.autostartEnabled()).toBeFalse();
      expect(el().querySelector<HTMLInputElement>('.settings-card__autostart input')!.checked).toBeFalse();
    });

    it('treats an autostart answer that says it failed as a failure', async () => {
      api.updateAutostartSettings.and.resolveTo(refused);

      await component.setAutostart(true);

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Startup.SaveFailed), { variant: 'error' });
      expect(component.autostartEnabled()).toBeFalse();
    });

    it('tells the user when HTTPS could not be saved, reloads the network and puts the switch back', async () => {
      component.network.update(state => ({ ...state!, tlsCertificateConfigured: true }));
      await settle();
      api.updateNetworkSettings.and.rejectWith(new Error('offline'));
      api.getNetworkSettings.calls.reset();

      el().querySelector<HTMLInputElement>('.settings-card__https input')!.click();
      await settle();

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Network.Tls.SaveFailed), { variant: 'error' });
      expect(api.getNetworkSettings).toHaveBeenCalledTimes(1);
      expect(el().querySelector<HTMLInputElement>('.settings-card__https input')!.checked).toBeFalse();
    });

    it('tells the user when the update channel could not be changed', async () => {
      spyOn(TestBed.inject(UpdateService), 'setChannel').and.rejectWith(new Error('offline'));

      component.selectChannel('stable');
      await settle();

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Update.ChannelChangeFailed), { variant: 'error' });
    });

    it('tells the user when developer mode could not be turned off and puts the switch back', async () => {
      api.updateDeveloperSettings.and.rejectWith(new Error('offline'));
      await recreate('/settings', true);
      await openAdvanced();
      toast = spyOn(TestBed.inject(ToastService), 'show');

      el().querySelector<HTMLInputElement>('.settings-advanced__devtools input')!.click();
      await settle();

      expect(toast).toHaveBeenCalledOnceWith(message(AppStrings.Settings.Developer.SaveFailed), { variant: 'error' });
      expect(el().querySelector<HTMLInputElement>('.settings-advanced__devtools input')!.checked).toBeTrue();
    });
  });
});
