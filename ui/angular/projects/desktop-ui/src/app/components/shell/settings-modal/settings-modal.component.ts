import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, linkedSignal, signal } from '@angular/core';
import { AppStrings, GetNetworkSettingsResponse, Strings } from '@macro-deck/runtime';
import { ApiService, ButtonComponent, LocalizationService, SegmentedControlComponent, SegmentedOption, ToastService, ToggleSwitchComponent, TranslatePipe } from '@shared';
import { LoadingStateComponent } from '../../feedback/loading-state/loading-state.component';
import { ConfirmationModalComponent } from '../../overlay/confirmation-modal/confirmation-modal.component';
import { cultureDisplayName } from '../../../localization/culture-display.util';
import { NavItem, NavItemGroup } from '../../../domain/navigation.interface';
import { DeveloperModeService } from '../../../services/developer-mode.service';
import { BackupService } from '../../../services/backup.service';
import { UpdateService } from '../../../services/update.service';
import { RestartNoticeService } from '../../../services/restart-notice.service';
import { SettingsCategory, SettingsModalService } from '../../../services/settings-modal.service';
import { AboutSettingsComponent } from './sections/about-settings.component';
import { AdbSettingsComponent } from './sections/adb-settings.component';
import { AiClientsSettingsComponent } from './sections/ai-clients-settings.component';
import { AppearanceSettingsComponent } from './sections/appearance-settings.component';
import { BackupsSettingsComponent } from './sections/backups-settings.component';
import { DeveloperSettingsComponent } from './sections/developer-settings.component';
import { ExperimentsSettingsComponent } from './sections/experiments-settings.component';
import { LanguageSettingsComponent } from './sections/language-settings.component';
import { CompanionAppSettingsComponent } from './sections/companion-app-settings.component';
import { HttpSettingsComponent } from './sections/http-settings.component';
import { LoggingSettingsComponent } from './sections/logging-settings.component';
import { MigrationSettingsComponent } from './sections/migration-settings.component';
import { NetworkSettingsComponent } from './sections/network-settings.component';
import { SecuritySettingsComponent } from './sections/security-settings.component';
import { StartupSettingsComponent } from './sections/startup-settings.component';
import { UsbSettingsComponent } from './sections/usb-settings.component';

interface SettingsCategoryItem extends NavItem {
  id: SettingsCategory;
}

interface SettingsCategoryGroup extends NavItemGroup {
  items: SettingsCategoryItem[];
}

/** Categories the Advanced section lists, in order. Experiments is added last, only with developer mode. */
const ADVANCED_CATEGORIES: readonly SettingsCategory[] = [
  'appearance', 'security', 'usb', 'license', 'ai-clients', 'adb', 'http', 'logging', 'developer', 'migration', 'about',
];

const LANGUAGES = ['es', 'en'] as const;

@Component({
  selector: 'app-settings-modal',
  standalone: true,
  imports: [ButtonComponent, ConfirmationModalComponent, LoadingStateComponent, SegmentedControlComponent,
    ToggleSwitchComponent, TranslatePipe,
    AppearanceSettingsComponent,
    StartupSettingsComponent, LanguageSettingsComponent,
    SecuritySettingsComponent, NetworkSettingsComponent, AdbSettingsComponent,
    UsbSettingsComponent,
    CompanionAppSettingsComponent, AiClientsSettingsComponent,
    BackupsSettingsComponent, MigrationSettingsComponent,
    HttpSettingsComponent, LoggingSettingsComponent, DeveloperSettingsComponent, ExperimentsSettingsComponent, AboutSettingsComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './settings-modal.component.html',
  styleUrls: ['./settings-modal.component.scss'],
})
export class SettingsModalComponent {
  private readonly settingsModal = inject(SettingsModalService);
  protected readonly restartNotice = inject(RestartNoticeService);
  private readonly developerMode = inject(DeveloperModeService);

  private readonly api = inject(ApiService);
  private readonly updates = inject(UpdateService);
  private readonly backups = inject(BackupService);
  private readonly toasts = inject(ToastService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly activeCategory = this.settingsModal.activeCategory;
  readonly detailCategory = this.settingsModal.detailCategory;

  private readonly localization = inject(LocalizationService);

  readonly categoryGroups = computed<SettingsCategoryGroup[]>(() => {
    const text = (key: string): string => this.localization.translateKey(key);
    const experiments: SettingsCategoryItem[] = this.developerMode.enabled()
      ? [{ id: 'experiments', label: text(AppStrings.Settings.Experiments.Heading), icon: 'sparkles' }]
      : [];

    return [
      {
        label: text(Strings.Settings.General),
        items: [
          { id: 'appearance', label: text(Strings.Settings.Appearance), icon: 'sun' },
          { id: 'startup', label: text(Strings.Settings.Startup), icon: 'power' },
          { id: 'language', label: text(Strings.Settings.Language), icon: 'globe' },
        ],
      },
      {
        label: text(Strings.Settings.Connectivity),
        items: [
          { id: 'network', label: text(Strings.Settings.Network), icon: 'wifi' },
          { id: 'usb', label: text(AppStrings.Settings.Usb.Heading), icon: 'usb' },
          { id: 'license', label: text(AppStrings.Settings.CompanionApp.Heading), icon: 'device-tablet' },
          { id: 'ai-clients', label: text(AppStrings.Settings.Mcp.Heading), icon: 'bot' },
        ],
      },

      {
        label: text(Strings.Settings.PrivacyAndSecurity),
        items: [
          { id: 'security', label: text(Strings.Settings.Security), icon: 'lock' },
        ],
      },
      {
        label: text(Strings.Settings.BackupAndData),
        items: [
          { id: 'backups', label: text(Strings.Settings.Backups), icon: 'layers' },
          { id: 'migration', label: text(AppStrings.Migration.NavLabel), icon: 'download' },
        ],
      },
      {
        label: text(Strings.Settings.Advanced),
        items: [
          { id: 'adb', label: text(Strings.Settings.Adb), icon: 'device-phone' },
          { id: 'http', label: text(AppStrings.Settings.Http.Heading), icon: 'globe' },
          { id: 'logging', label: text(Strings.Settings.Logging), icon: 'file-text' },
          { id: 'developer', label: text(Strings.Settings.Developer), icon: 'code' },
          ...experiments,
        ],
      },
      {
        items: [{ id: 'about', label: text(Strings.Settings.About), icon: 'info' }],
      },
    ];
  });

  readonly detailLabel = computed(() => {
    const id = this.detailCategory();
    const items = this.categoryGroups().flatMap(group => group.items);
    return items.find(category => category.id === id)?.label ?? '';
  });

  readonly advancedOpen = signal(false);

  readonly advancedItems = computed<SettingsCategoryItem[]>(() => {
    const items = this.categoryGroups().flatMap(group => group.items);
    const ids: SettingsCategory[] = [...ADVANCED_CATEGORIES, ...(this.developerMode.enabled() ? ['experiments' as const] : [])];
    return ids
      .map(id => items.find(item => item.id === id))
      .filter((item): item is SettingsCategoryItem => item !== undefined);
  });

  // Local to the switch so a cancelled confirmation can put it back where the host has it.
  readonly devToolsChecked = linkedSignal(() => this.developerMode.enabled());
  readonly devToolsConfirmOpen = signal(false);

  readonly autostartSupported = signal(false);
  readonly autostartEnabled = signal(false);
  readonly autostartBusy = signal(false);
  private readonly openMinimized = signal(false);

  readonly languageOptions = computed<SegmentedOption[]>(() =>
    LANGUAGES.map(culture => ({ value: culture, label: cultureDisplayName(culture) })));
  readonly language = computed(() => this.localization.culture().split('-')[0].toLowerCase());

  readonly network = signal<GetNetworkSettingsResponse | null>(null);
  readonly addresses = signal<string[]>([]);
  readonly httpsBusy = signal(false);

  readonly channelOptions = computed<SegmentedOption[]>(() => [
    { value: 'stable', label: this.localization.translateKey(AppStrings.Settings.Update.ChannelStable) },
    { value: 'beta', label: this.localization.translateKey(AppStrings.Settings.Update.ChannelBeta) },
  ]);
  readonly channel = this.updates.channel;
  readonly version = this.updates.currentVersion;
  readonly hasUpdateBridge = this.updates.hasBridge;
  readonly betaConfirmOpen = signal(false);

  readonly exportBusy = signal(false);

  constructor() {
    void this.restartNotice.refresh();
    void this.developerMode.ensureLoaded();
    void this.loadAutostart();
    void this.loadNetwork();

    effect(() => {
      if (this.activeCategory() === 'experiments' && !this.developerMode.enabled()) {
        this.settingsModal.setCategory('developer');
      }
    });
  }

  open(category: SettingsCategory): void {
    this.settingsModal.open(category);
  }

  back(): void {
    this.settingsModal.open();
  }

  toggleAdvanced(): void {
    this.advancedOpen.update(open => !open);
  }

  restartNow(): void {
    void this.restartNotice.restartNow();
  }

  requestDevTools(value: boolean, toggle?: ToggleSwitchComponent): void {
    this.devToolsChecked.set(value);
    if (value) {
      this.devToolsConfirmOpen.set(true);
      return;
    }
    void this.applyDevTools(false, toggle);
  }

  confirmDevTools(): void {
    this.devToolsConfirmOpen.set(false);
    void this.applyDevTools(true);
  }

  cancelDevTools(): void {
    this.devToolsConfirmOpen.set(false);
    this.devToolsChecked.set(this.developerMode.enabled());
  }

  async setAutostart(value: boolean, toggle?: ToggleSwitchComponent): Promise<void> {
    if (!this.autostartSupported() || this.autostartBusy()) {
      return;
    }
    this.autostartBusy.set(true);
    this.autostartEnabled.set(value);
    try {
      const response = await this.api.updateAutostartSettings({ enabled: value, openMinimized: this.openMinimized() });
      this.autostartEnabled.set(response.enabled);
      this.openMinimized.set(response.openMinimized);
      if (!response.success) {
        this.failSave(AppStrings.Settings.Startup.SaveFailed);
        this.restoreSwitch(toggle, 'settings-card__autostart', response.enabled);
      }
    } catch {
      this.autostartEnabled.set(!value);
      this.restoreSwitch(toggle, 'settings-card__autostart', !value);
      this.failSave(AppStrings.Settings.Startup.SaveFailed);
      await this.loadAutostart();
    } finally {
      this.autostartBusy.set(false);
    }
  }

  async selectLanguage(culture: string): Promise<void> {
    if (culture === this.language()) {
      return;
    }
    try {
      await this.localization.setCulture(culture);
    } catch {
    }
    if (this.language() !== culture) {
      this.failSave(AppStrings.Settings.Language.ChangeFailed);
    }
  }

  async setHttps(value: boolean, toggle?: ToggleSwitchComponent): Promise<void> {
    const state = this.network();
    if (!state || !state.tlsCertificateConfigured || this.httpsBusy()) {
      return;
    }
    this.httpsBusy.set(true);
    try {
      const response = await this.api.updateNetworkSettings({ publicPort: state.publicPort, tlsEnabled: value });
      this.network.set(response);
      void this.restartNotice.refresh();
      if (!response.success) {
        this.toasts.show(
          response.error ?? this.localization.translateKey(AppStrings.Settings.Network.Tls.SaveFailed),
          { variant: 'error' });
        this.restoreSwitch(toggle, 'settings-card__https', response.tlsEnabled);
      }
    } catch {
      this.restoreSwitch(toggle, 'settings-card__https', state.tlsEnabled);
      this.failSave(AppStrings.Settings.Network.Tls.SaveFailed);
      await this.loadNetwork();
    } finally {
      this.httpsBusy.set(false);
    }
  }

  selectChannel(value: string): void {
    if (value === this.channel()) {
      return;
    }
    if (value === 'beta') {
      this.betaConfirmOpen.set(true);
      return;
    }
    void this.applyChannel('stable');
  }

  confirmBeta(): void {
    this.betaConfirmOpen.set(false);
    void this.applyChannel('beta');
  }

  cancelBeta(): void {
    this.betaConfirmOpen.set(false);
  }

  checkForUpdates(): void {
    void this.updates.check();
  }

  async exportBackup(): Promise<void> {
    if (this.exportBusy()) {
      return;
    }
    this.exportBusy.set(true);
    try {
      const result = await this.backups.createBackup();
      if (!result.ok) {
        if (!result.cancelled) {
          this.toasts.show(result.error, { variant: 'error' });
        }
        return;
      }
      if (!result.backup) {
        this.toasts.show(this.localization.translateKey(AppStrings.Errors.Backup.CreateFailed), { variant: 'error' });
        return;
      }
      const outcome = await this.backups.downloadBackup(result.backup);
      if (outcome.status === 'error') {
        this.toasts.show(outcome.message, { variant: 'error' });
      } else if (outcome.status === 'saved' && outcome.path) {
        this.toasts.show(
          this.localization.translateKey(AppStrings.Settings.Backups.DownloadSaved),
          { detail: outcome.path, variant: 'success' });
      }
    } finally {
      this.exportBusy.set(false);
    }
  }

  private async applyDevTools(value: boolean, toggle?: ToggleSwitchComponent): Promise<void> {
    try {
      const applied = await this.api.updateDeveloperSettings({ enabled: value });
      this.devToolsChecked.set(applied.enabled);
    } catch {
      this.devToolsChecked.set(this.developerMode.enabled());
      this.restoreSwitch(toggle, 'settings-advanced__devtools', this.devToolsChecked());
      this.failSave(AppStrings.Settings.Developer.SaveFailed);
    }
  }

  private async applyChannel(next: 'stable' | 'beta'): Promise<void> {
    try {
      await this.updates.setChannel(next);
    } catch {
      this.failSave(AppStrings.Settings.Update.ChannelChangeFailed);
    }
  }

  /**
   * Puts a switch back on the real value. The native checkbox flips on click and,
   * when the save fails before the next render, the bound value never changes, so
   * the binding alone would leave the box showing the wrong state.
   */
  private restoreSwitch(toggle: ToggleSwitchComponent | undefined, row: string, value: boolean): void {
    if (!toggle) {
      return;
    }
    toggle.checked = value;
    const input = this.host.nativeElement.querySelector<HTMLInputElement>(`.${row} input`);
    if (input) {
      input.checked = value;
    }
  }

  private failSave(key: string): void {
    this.toasts.show(this.localization.translateKey(key), { variant: 'error' });
  }

  private async loadAutostart(): Promise<void> {
    try {
      const state = await this.api.getAutostartSettings();
      this.autostartSupported.set(state.supported);
      this.autostartEnabled.set(state.enabled);
      this.openMinimized.set(state.openMinimized);
    } catch {
    }
  }

  private async loadNetwork(): Promise<void> {
    try {
      this.network.set(await this.api.getNetworkSettings());
    } catch {
    }
    try {
      const info = await this.api.getConnectionInfo();
      this.addresses.set(info.endpoints.map(endpoint => `${endpoint.address}:${endpoint.port}`));
    } catch {
    }
  }
}
