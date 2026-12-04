import { provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { AppStrings, IpcIntegration, PluginInstallActionResponse, TransportError } from '@macro-deck/runtime';
import { ApiService, LocalizationService } from '@shared';
import { GetPluginPackagesResponse } from '../../../domain/plugin-package';
import { IntegrationService } from '../../../services/integration.service';
import { IntegrationsOverviewComponent } from './integrations-overview.component';

interface Deferred<T> {
  promise: Promise<T>;
  resolve(value: T): void;
}

function deferred<T>(): Deferred<T> {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>(res => {
    resolve = res;
  });
  return { promise, resolve };
}

describe('IntegrationsOverviewComponent', () => {
  let fixture: ComponentFixture<IntegrationsOverviewComponent>;
  let apiSpy: jasmine.SpyObj<ApiService>;
  let routerSpy: jasmine.SpyObj<Router>;

  function integrationDto(overrides: Partial<IpcIntegration>): IpcIntegration {
    return {
      id: 'app.test.integration',
      name: 'Test Integration',
      version: '1.0.0',
      isInternal: true,
      enabled: true,
      actionCount: 0,
      variableCount: 0,
      supportsConfigFlow: false,
      allowsMultipleConfigurations: false,
      configuredEntryCount: 0,
      hasIcon: false,
      issueCount: 0,
      issueSeverity: null,
      ...overrides,
    } as IpcIntegration;
  }

  function installResponse(overrides: Record<string, unknown> = {}): PluginInstallActionResponse {
    return {
      success: true,
      pluginId: 'lunatic.streaming',
      version: '1.0.0',
      activated: true,
      rolledBack: false,
      warnings: [],
      ...overrides,
    } as PluginInstallActionResponse;
  }

  const streaming = {
    id: 'lunatic.streaming',
    name: 'Streaming',
    description: 'Tools for streamers',
    includes: ['OBS', 'Twitch', 'YouTube'],
    version: '1.2.0',
  };
  const audio = {
    id: 'lunatic/audio',
    name: 'Audio',
    description: 'Audio tools',
    includes: ['Voicemeeter', 'SoundPad'],
    version: '0.9.0',
  };

  async function setup(
    integrations: IpcIntegration[],
    packages: Promise<GetPluginPackagesResponse> = Promise.resolve({ status: 'ok', packages: [streaming, audio] }),
  ): Promise<void> {
    apiSpy = jasmine.createSpyObj<ApiService>('ApiService', [
      'getIntegrations',
      'getIntegrationIconUrl',
      'startConfigFlow',
      'onNotification',
      'getPluginPackages',
      'installPluginPackage',
    ]);
    apiSpy.getIntegrations.and.resolveTo({ integrations });
    apiSpy.startConfigFlow.and.resolveTo({ supported: false });
    apiSpy.onNotification.and.returnValue(new Subject().asObservable());
    Object.defineProperty(apiSpy, 'connectionStateSignal', { value: signal('connected') });
    apiSpy.getPluginPackages.and.returnValue(packages);
    routerSpy = jasmine.createSpyObj<Router>('Router', ['navigate']);
    routerSpy.navigate.and.resolveTo(true);

    TestBed.configureTestingModule({
      imports: [IntegrationsOverviewComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        { provide: Router, useValue: routerSpy },
        IntegrationService,
        { provide: ApiService, useValue: apiSpy },
      ],
    });
    // The Integrations page loads the list; the overview only reads it.
    await TestBed.inject(IntegrationService).loadIntegrations();
    fixture = TestBed.createComponent(IntegrationsOverviewComponent);
    fixture.detectChanges();
    await settle();
  }

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    await fixture.whenStable();
    fixture.detectChanges();
  }

  const text = (key: string, params?: Record<string, unknown>): string =>
    TestBed.inject(LocalizationService).translateKey(key, params);
  const root = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const cards = (): HTMLElement[] => Array.from(root().querySelectorAll<HTMLElement>('.builtin-card'));
  const packageCards = (): HTMLElement[] => Array.from(root().querySelectorAll<HTMLElement>('.package-card'));
  const clean = (value: string | null | undefined): string => (value ?? '').replace(/\s+/g, ' ').trim();
  const packageButton = (index: number): HTMLButtonElement =>
    packageCards()[index].querySelector('button') as HTMLButtonElement;

  describe('built-in cards', () => {
    it('shows one card per built-in integration and leaves installed plugins to the Plugins page', async () => {
      await setup([
        integrationDto({ id: 'b', name: 'Beta' }),
        integrationDto({ id: 'a', name: 'Alpha' }),
        integrationDto({ id: 'plugin.example', name: 'Example Plugin', isInternal: false }),
      ]);

      expect(cards().map(card => clean(card.querySelector('.builtin-card__name')?.textContent)))
        .toEqual(['Alpha', 'Beta']);
    });

    const cases: {
      label: string;
      dto: Partial<IpcIntegration>;
      status: string;
      statusKey: string;
      actionKey: string;
    }[] = [
      {
        label: 'not configured: it needs setup and has no entry yet',
        dto: { enabled: false, supportsConfigFlow: true, requiresConfiguration: true, configuredEntryCount: 0 },
        status: 'unconfigured',
        statusKey: AppStrings.Integrations.Page.StatusNotConfigured,
        actionKey: AppStrings.Integrations.Page.ConfigureAction,
      },
      {
        label: 'connected: enabled with at least one configured entry',
        dto: { enabled: true, supportsConfigFlow: true, configuredEntryCount: 1 },
        status: 'connected',
        statusKey: AppStrings.Integrations.Page.StatusConnected,
        actionKey: AppStrings.Integrations.Page.SettingsAction,
      },
      {
        label: 'active: enabled and nothing to configure',
        dto: { enabled: true, supportsConfigFlow: false },
        status: 'active',
        statusKey: AppStrings.Integrations.Page.StatusActive,
        actionKey: AppStrings.Integrations.Page.SettingsAction,
      },
      {
        label: 'off: turned off',
        dto: { enabled: false, supportsConfigFlow: false },
        status: 'off',
        statusKey: AppStrings.Integrations.Page.StatusOff,
        actionKey: AppStrings.Integrations.Page.SettingsAction,
      },
    ];

    for (const testCase of cases) {
      it(`says ${testCase.label}, with an icon, a word and the right button`, async () => {
        await setup([integrationDto(testCase.dto)]);

        const card = cards()[0];
        const status = card.querySelector('.builtin-card__status') as HTMLElement;
        expect(card.getAttribute('data-status')).toBe(testCase.status);
        expect(clean(status.textContent)).toBe(text(testCase.statusKey));
        expect(status.querySelector('.icon')).not.toBeNull();
        expect(clean(card.querySelector('button')?.textContent)).toBe(text(testCase.actionKey));
      });
    }

    it('adds a red warning with the issue count when the integration reports issues', async () => {
      await setup([integrationDto({ issueCount: 2, issueSeverity: 'error' })]);

      const issues = cards()[0].querySelector('.builtin-card__issues') as HTMLElement;
      expect(issues).not.toBeNull();
      expect(issues.querySelector('.icon')).not.toBeNull();
      expect(clean(issues.textContent)).toContain('2');
    });

    it('shows no warning when there are no issues', async () => {
      await setup([integrationDto({ issueCount: 0 })]);

      expect(cards()[0].querySelector('.builtin-card__issues')).toBeNull();
    });

    it('opens the integration page from Settings', async () => {
      await setup([integrationDto({ enabled: true })]);

      (cards()[0].querySelector('button') as HTMLButtonElement).click();
      await settle();

      expect(routerSpy.navigate).toHaveBeenCalledWith(['/integrations', 'app.test.integration']);
    });

    it('opens the setup flow from Configure and not the integration page', async () => {
      await setup([integrationDto({ enabled: false, supportsConfigFlow: true })]);

      (cards()[0].querySelector('button') as HTMLButtonElement).click();
      await settle();

      expect(root().querySelector('shared-config-flow-dialog')).not.toBeNull();
      expect(routerSpy.navigate).not.toHaveBeenCalled();
    });
  });

  describe('available plugin packages', () => {
    it('shows a loading state while the host is answering', async () => {
      const pending = deferred<GetPluginPackagesResponse>();
      await setup([], pending.promise);

      expect(root().querySelector('.packages shared-loading-state')).not.toBeNull();
      expect(packageCards().length).toBe(0);

      pending.resolve({ status: 'empty', packages: [] });
      await settle();
      expect(root().querySelector('.packages shared-loading-state')).toBeNull();
    });

    it('asks for the list once when the page opens', async () => {
      await setup([]);

      expect(apiSpy.getPluginPackages).toHaveBeenCalledTimes(1);
    });

    it('lists one card per package with what it includes, its version and an install button', async () => {
      await setup([]);

      expect(packageCards().length).toBe(2);
      const first = packageCards()[0];
      expect(clean(first.querySelector('.package-card__name')?.textContent))
        .toBe(text(AppStrings.Integrations.Page.PackageName, { name: 'Streaming' }));
      expect(clean(first.querySelector('.package-card__includes')?.textContent)).toBe('OBS, Twitch, YouTube');
      expect(clean(first.querySelector('.package-card__version')?.textContent))
        .toBe(text(AppStrings.Integrations.Page.PackageVersion, { version: '1.2.0' }));
      expect(clean(packageButton(0).textContent)).toBe(text(AppStrings.Integrations.Page.PackageInstallAction));
    });

    it('says there are no packages yet, without any button', async () => {
      await setup([], Promise.resolve({ status: 'empty', packages: [] }));

      const section = root().querySelector('.packages') as HTMLElement;
      expect(clean(section.textContent)).toContain(text(AppStrings.Integrations.Page.PackagesEmpty));
      expect(section.querySelector('button')).toBeNull();
    });

    it('says the list could not be read and asks again when Retry is pressed', async () => {
      await setup([], Promise.resolve({ status: 'unavailable', packages: [] }));

      const section = root().querySelector('.packages') as HTMLElement;
      expect(clean(section.textContent)).toContain(text(AppStrings.Integrations.Page.PackagesUnavailable));
      const retry = section.querySelector('button') as HTMLButtonElement;
      expect(clean(retry.textContent)).toBe(text(AppStrings.Integrations.Page.PackagesRetryAction));

      apiSpy.getPluginPackages.and.resolveTo({ status: 'ok', packages: [streaming] });
      retry.click();
      await settle();

      expect(apiSpy.getPluginPackages).toHaveBeenCalledTimes(2);
      expect(packageCards().length).toBe(1);
    });

    it('treats a failed request like an unavailable list', async () => {
      await setup([], Promise.reject(new Error('offline')));

      const section = root().querySelector('.packages') as HTMLElement;
      expect(clean(section.textContent)).toContain(text(AppStrings.Integrations.Page.PackagesUnavailable));
      expect(section.querySelector('button')).not.toBeNull();
    });

    it('installs the package that was pressed, and only that one', async () => {
      await setup([]);
      apiSpy.installPluginPackage.and.resolveTo(installResponse());

      packageButton(1).click();
      await settle();

      expect(apiSpy.installPluginPackage).toHaveBeenCalledOnceWith('lunatic/audio');
    });

    it('disables the button while installing and confirms when it is done', async () => {
      await setup([]);
      const pending = deferred<PluginInstallActionResponse>();
      apiSpy.installPluginPackage.and.returnValue(pending.promise);

      packageButton(0).click();
      await settle();

      expect(packageButton(0).disabled).toBeTrue();
      expect(packageButton(1).disabled).toBeFalse();

      pending.resolve(installResponse());
      await settle();

      expect(clean(packageCards()[0].textContent))
        .toContain(text(AppStrings.Integrations.Page.PackageInstalled, { name: 'Streaming' }));
      expect(packageCards()[0].querySelector('button')).toBeNull();
    });

    it('reloads the integrations after a package is installed', async () => {
      await setup([]);
      apiSpy.installPluginPackage.and.resolveTo(installResponse());
      apiSpy.getIntegrations.calls.reset();

      packageButton(0).click();
      await settle();

      expect(apiSpy.getIntegrations).toHaveBeenCalledTimes(1);
    });

    const failures: { label: string; error: unknown; key: string }[] = [
      {
        label: 'a download error',
        error: new TransportError(400, 'Bad Request', 'download'),
        key: AppStrings.Integrations.Page.PackageDownloadFailed,
      },
      {
        label: 'a checksum error',
        error: new TransportError(400, 'Bad Request', 'checksum'),
        key: AppStrings.Integrations.Page.PackageChecksumFailed,
      },
      {
        label: 'a missing package',
        error: new TransportError(404, 'Not Found'),
        key: AppStrings.Integrations.Page.PackageInstallFailed,
      },
    ];

    for (const failure of failures) {
      it(`explains ${failure.label} on the card and lets the user try again`, async () => {
        await setup([]);
        apiSpy.installPluginPackage.and.rejectWith(failure.error);

        packageButton(0).click();
        await settle();

        expect(clean(packageCards()[0].textContent)).toContain(text(failure.key));
        expect(packageButton(0).disabled).toBeFalse();
      });
    }

    it('explains a refused installation that came back as a normal response', async () => {
      await setup([]);
      apiSpy.installPluginPackage.and.resolveTo(
        installResponse({ success: false, error: { code: 'x', message: 'refused' } }));

      packageButton(0).click();
      await settle();

      expect(clean(packageCards()[0].textContent)).toContain(text(AppStrings.Integrations.Page.PackageInstallFailed));
      expect(packageButton(0).disabled).toBeFalse();
    });
  });
});
