import { computed, inject, Injectable, signal } from '@angular/core';
import { AppStrings, Strings } from '@macro-deck/runtime';
import { ApiService, LocalizationService } from '@shared';
import { NavItem } from '../domain/navigation.interface';
import { DeveloperModeService } from './developer-mode.service';
import { NotificationCenterService } from './notification-center.service';
import { SecretApprovalService } from './secret-approval.service';

/** An entry of the editor sidebar: a navigation item plus what the EdSidebar design adds to it. */
export interface SidebarNavItem extends NavItem {
  /** Name shown in the collapsed tooltip and used as its accessible name, when it differs from the label. */
  tooltip?: string;
  /** Why the item is disabled, in words: shown beside the label, never only by dimming. */
  reason?: string;
  /** `waiting` is the amber clock count of something that needs an answer; `neutral` is a plain count. */
  tone?: 'neutral' | 'waiting';
}

export interface SidebarNavGroup {
  /** Title over the group. Leave it out for the untitled main group. */
  label?: string;
  items: SidebarNavItem[];
}

const MAX_INDICATOR_COUNT = 99;

export function formatBuildVersion(version: string, isDevelopmentBuild: boolean, commit: string | null): string {
  return isDevelopmentBuild ? `dev/${commit ?? 'unknown'}` : version;
}

export const SIDEBAR_COLLAPSED_KEY = 'md.sidebar.userCollapsed';

function readPersistedCollapsed(): boolean {
  try {
    return localStorage.getItem(SIDEBAR_COLLAPSED_KEY) === '1';
  } catch {
    return false;
  }
}

function writePersistedCollapsed(collapsed: boolean): void {
  try {
    localStorage.setItem(SIDEBAR_COLLAPSED_KEY, collapsed ? '1' : '0');
  } catch {
  }
}

export const SIDEBAR_EXPANDED_WIDTH = 240;
export const SIDEBAR_COLLAPSED_WIDTH = 64;

export const MIN_CONTENT_WIDTH_REM = 44;

export function isWorkspaceConstrained(availableWidth: number, rootFontSizePx: number): boolean {
  return availableWidth - SIDEBAR_EXPANDED_WIDTH < MIN_CONTENT_WIDTH_REM * rootFontSizePx;
}

@Injectable({
  providedIn: 'root'
})
export class NavigationService {
  private readonly localization = inject(LocalizationService);
  private readonly api = inject(ApiService);
  private readonly notificationCenter = inject(NotificationCenterService);
  private readonly secretApprovals = inject(SecretApprovalService);
  private readonly developerMode = inject(DeveloperModeService);

  private readonly userCollapsed = signal(readPersistedCollapsed());
  private readonly spaceConstrained = signal(false);
  private readonly constraintOverride = signal(false);

  readonly isSidebarCollapsed = computed(() => {
    return this.userCollapsed() || (this.spaceConstrained() && !this.constraintOverride());
  });

  readonly appVersion = signal(this.localization.translateKey(Strings.Common.Loading));
  readonly isBeta = signal(false);
  readonly isDevelopmentBuild = signal(false);
  private readonly developmentCommit = signal<string | null>(null);
  readonly versionLabel = computed(() => {
    return formatBuildVersion(this.appVersion(), this.isDevelopmentBuild(), this.developmentCommit());
  });

  // Every sidebar destination lives here. Plugins, Devices and Settings are pages of their own.
  readonly mainNavGroups = computed<SidebarNavGroup[]>(() => {
    const text = (key: string, params?: Record<string, unknown>): string =>
      this.localization.translateKey(key, params);
    const connected = this.api.connectionStateSignal() === 'connected';
    const pendingApprovals = this.secretApprovals.count();

    const plugins: SidebarNavItem = {
      id: 'plugins', label: text(AppStrings.Nav.Plugins), icon: 'store', route: '/plugins',
    };
    if (!connected) {
      plugins.disabled = true;
      plugins.reason = text(AppStrings.Nav.Offline);
    }

    const tools: SidebarNavItem[] = [
      { id: 'scripts', label: text(AppStrings.Nav.Scripts), icon: 'list-play', route: '/scripts' },
      { id: 'automations', label: text(AppStrings.Nav.Automations), icon: 'zap', route: '/automations' },
      { id: 'variables', label: text(AppStrings.Nav.Variables), icon: 'braces-x', route: '/variables' },
      { id: 'library', label: text(AppStrings.Nav.Library), icon: 'layers', route: '/library' },
    ];
    if (pendingApprovals > 0) {
      tools.push({
        id: 'approvals',
        label: text(AppStrings.Nav.SecretApprovals),
        icon: 'shield-check',
        route: '/approvals',
        indicator: pendingApprovals > MAX_INDICATOR_COUNT ? `${MAX_INDICATOR_COUNT}+` : `${pendingApprovals}`,
        indicatorLabel: text(AppStrings.Nav.Waiting, { count: pendingApprovals }),
        tone: 'waiting',
      });
    }

    return [
      {
        items: [
          { id: 'deck', label: text(AppStrings.Nav.Deck), icon: 'grid', route: '/deck' },
          { id: 'integrations', label: text(AppStrings.Nav.Integrations), icon: 'puzzle', route: '/integrations' },
          plugins,
          { id: 'devices', label: text(AppStrings.Nav.Devices), icon: 'device-phone', route: '/devices' },
        ],
      },
      { label: text(AppStrings.Nav.Tools), items: tools },
    ];
  });

  readonly bottomNavItems = computed<SidebarNavItem[]>(() => {
    const text = (key: string, params?: Record<string, unknown>): string =>
      this.localization.translateKey(key, params);
    const hasNotifications = this.notificationCenter.hasNotifications();

    const items: SidebarNavItem[] = [];
    if (this.developerMode.enabled()) {
      items.push({
        id: 'developer',
        label: text(AppStrings.Nav.Development),
        tooltip: text(AppStrings.Nav.DeveloperTools),
        icon: 'code',
        route: '/developer',
      });
    }
    items.push(
      {
        id: 'notifications',
        label: text(AppStrings.Nav.Notifications),
        icon: 'bell',
        action: 'open-notifications',
        indicator: hasNotifications ? this.notificationCenter.badgeText() : null,
        indicatorLabel: hasNotifications
          ? text(AppStrings.Nav.NewCount, { count: this.notificationCenter.count() })
          : null,
        tone: 'neutral',
        activity: this.notificationCenter.hasActiveProgress(),
      },
      { id: 'settings', label: text(Strings.Settings.Title), icon: 'settings', route: '/settings' },
    );
    return items;
  });

  readonly isConnectionPanelOpen = signal(false);

  readonly isNotificationPanelOpen = signal(false);

  toggleNotificationPanel(): void {
    const open = !this.isNotificationPanelOpen();
    this.isNotificationPanelOpen.set(open);
    if (open) {
      this.isConnectionPanelOpen.set(false);
    }
  }

  closeNotificationPanel(): void {
    this.isNotificationPanelOpen.set(false);
  }

  toggleConnectionPanel(): void {
    const open = !this.isConnectionPanelOpen();
    this.isConnectionPanelOpen.set(open);
    if (open) {
      this.isNotificationPanelOpen.set(false);
    }
  }

  closeConnectionPanel(): void {
    this.isConnectionPanelOpen.set(false);
  }

  toggleSidebar(): void {
    if (this.isSidebarCollapsed()) {
      this.userCollapsed.set(false);
      if (this.spaceConstrained()) {
        this.constraintOverride.set(true);
      }
      writePersistedCollapsed(false);
    } else {
      this.userCollapsed.set(true);
      this.constraintOverride.set(false);
      writePersistedCollapsed(true);
    }
  }

  setSpaceConstrained(constrained: boolean): void {
    if (constrained === this.spaceConstrained()) return;
    this.spaceConstrained.set(constrained);
    this.constraintOverride.set(false);
  }

  setAppVersion(version: string, isBeta = false, isDevelopmentBuild = false, commit: string | null = null): void {
    this.appVersion.set(version);
    this.isBeta.set(isBeta);
    this.isDevelopmentBuild.set(isDevelopmentBuild);
    this.developmentCommit.set(isDevelopmentBuild ? commit : null);
  }
}
