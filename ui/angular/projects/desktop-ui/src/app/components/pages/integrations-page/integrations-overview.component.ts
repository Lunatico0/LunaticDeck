import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { AppStrings, TransportError } from '@macro-deck/runtime';
import { ApiService, ButtonComponent, ErrorBannerComponent, LocalizationKey, TranslatePipe } from '@shared';
import { PluginPackage, PluginPackageInstallError, PluginPackagesStatus } from '../../../domain/plugin-package';
import { ConfigFlowService } from '../../../services/config-flow.service';
import { Integration, IntegrationService } from '../../../services/integration.service';
import { ConfigFlowDialogComponent } from '../../config-flow/config-flow-dialog.component';
import { LoadingStateComponent } from '../../feedback/loading-state/loading-state.component';

type BuiltInStatus = 'unconfigured' | 'connected' | 'active' | 'off';

type PackagesView = 'loading' | PluginPackagesStatus;

type PackageInstallState =
  | { phase: 'installing' }
  | { phase: 'installed' }
  | { phase: 'failed'; messageKey: LocalizationKey };

interface StatusDisplay {
  icon: string;
  labelKey: LocalizationKey;
}

const STATUS_DISPLAY: Record<BuiltInStatus, StatusDisplay> = {
  unconfigured: { icon: 'icon-clock', labelKey: AppStrings.Integrations.Page.StatusNotConfigured },
  connected: { icon: 'icon-check', labelKey: AppStrings.Integrations.Page.StatusConnected },
  active: { icon: 'icon-check', labelKey: AppStrings.Integrations.Page.StatusActive },
  off: { icon: 'icon-power', labelKey: AppStrings.Integrations.Page.StatusOff },
};

const INSTALL_ERROR_KEYS: Record<PluginPackageInstallError, LocalizationKey> = {
  download: AppStrings.Integrations.Page.PackageDownloadFailed,
  checksum: AppStrings.Integrations.Page.PackageChecksumFailed,
};

/**
 * The Integrations route: the built-in integrations as cards, and the plugin packages the host
 * offers to install. Installed plugins are not listed here, they live on the Plugins route.
 */
@Component({
  selector: 'app-integrations-overview',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ButtonComponent, ConfigFlowDialogComponent, ErrorBannerComponent, LoadingStateComponent, TranslatePipe],
  templateUrl: './integrations-overview.component.html',
  styleUrls: ['./integrations-overview.component.scss'],
})
export class IntegrationsOverviewComponent implements OnInit {
  protected readonly integrationService = inject(IntegrationService);
  protected readonly configFlow = inject(ConfigFlowService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly configuringId = signal<string | null>(null);

  protected readonly packagesView = signal<PackagesView>('loading');
  protected readonly packages = signal<PluginPackage[]>([]);
  protected readonly installStates = signal<Record<string, PackageInstallState>>({});

  protected readonly builtIns = computed(() =>
    this.integrationService.integrations()
      .filter(integration => integration.isInternal)
      .sort((a, b) => a.name.localeCompare(b.name)));

  ngOnInit(): void {
    void this.loadPackages();
  }

  protected statusOf(integration: Integration): BuiltInStatus {
    if (!integration.enabled) {
      const needsSetup = integration.supportsConfigFlow
        && integration.requiresConfiguration
        && integration.configuredEntryCount === 0;
      return needsSetup ? 'unconfigured' : 'off';
    }
    return integration.supportsConfigFlow && integration.configuredEntryCount > 0 ? 'connected' : 'active';
  }

  protected display(integration: Integration): StatusDisplay {
    return STATUS_DISPLAY[this.statusOf(integration)];
  }

  protected iconUrl(integration: Integration): string | null {
    return integration.hasIcon ? this.api.getIntegrationIconUrl(integration.id, integration.iconVersion) : null;
  }

  protected openCard(integration: Integration): void {
    if (this.statusOf(integration) === 'unconfigured') {
      this.configuringId.set(integration.id);
      return;
    }
    void this.router.navigate(['/integrations', integration.id]);
  }

  protected async onConfigFlowClosed(completed: boolean): Promise<void> {
    this.configuringId.set(null);
    if (completed) {
      await this.integrationService.loadIntegrations();
    }
  }

  protected async loadPackages(): Promise<void> {
    this.packagesView.set('loading');
    try {
      const response = await this.api.getPluginPackages();
      this.packages.set(response.status === 'ok' ? response.packages : []);
      this.packagesView.set(response.status);
    } catch {
      this.packages.set([]);
      this.packagesView.set('unavailable');
    }
  }

  protected installStateOf(pkg: PluginPackage): PackageInstallState | null {
    return this.installStates()[pkg.id] ?? null;
  }

  protected async install(pkg: PluginPackage): Promise<void> {
    if (this.installStateOf(pkg)?.phase === 'installing') {
      return;
    }

    this.setInstallState(pkg.id, { phase: 'installing' });
    try {
      const result = await this.api.installPluginPackage(pkg.id);
      if (!result.success) {
        this.setInstallState(pkg.id, { phase: 'failed', messageKey: AppStrings.Integrations.Page.PackageInstallFailed });
        return;
      }
      this.setInstallState(pkg.id, { phase: 'installed' });
    } catch (error) {
      this.setInstallState(pkg.id, { phase: 'failed', messageKey: this.failureKey(error) });
      return;
    }

    await this.integrationService.loadIntegrations();
  }

  private failureKey(error: unknown): LocalizationKey {
    if (error instanceof TransportError && error.status === 400) {
      const reason = error.code as PluginPackageInstallError | undefined;
      if (reason !== undefined && reason in INSTALL_ERROR_KEYS) {
        return INSTALL_ERROR_KEYS[reason];
      }
    }
    return AppStrings.Integrations.Page.PackageInstallFailed;
  }

  private setInstallState(id: string, state: PackageInstallState): void {
    this.installStates.update(current => ({ ...current, [id]: state }));
  }
}
