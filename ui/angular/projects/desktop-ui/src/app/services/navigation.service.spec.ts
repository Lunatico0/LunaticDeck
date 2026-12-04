import { provideZonelessChangeDetection, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { EMPTY } from 'rxjs';

import { AppStrings } from '@macro-deck/runtime';
import { ApiService, LocalizationService } from '@shared';
import { DeveloperModeService } from './developer-mode.service';
import { NotificationCenterService } from './notification-center.service';
import { SecretApprovalService } from './secret-approval.service';

import {
  isWorkspaceConstrained,
  MIN_CONTENT_WIDTH_REM,
  NavigationService,
  SIDEBAR_COLLAPSED_KEY,
  SIDEBAR_EXPANDED_WIDTH,
} from './navigation.service';
import { provideLocalizationTesting } from '../../testing/localization-test-support';

function isolateSidebarPreference(): void {
  let storedValue: string | null = null;

  beforeEach(() => {
    storedValue = localStorage.getItem(SIDEBAR_COLLAPSED_KEY);
    localStorage.removeItem(SIDEBAR_COLLAPSED_KEY);
  });

  afterEach(() => {
    if (storedValue === null) {
      localStorage.removeItem(SIDEBAR_COLLAPSED_KEY);
    } else {
      localStorage.setItem(SIDEBAR_COLLAPSED_KEY, storedValue);
    }
  });
}

describe('isWorkspaceConstrained', () => {
  const threshold = (rootFontSizePx: number): number => SIDEBAR_EXPANDED_WIDTH + MIN_CONTENT_WIDTH_REM * rootFontSizePx;

  it('is not constrained just above the threshold at the default 16px root', () => {
    const availableWidth = threshold(16) + 1;
    expect(isWorkspaceConstrained(availableWidth, 16)).toBeFalse();
  });

  it('is constrained just below the threshold at the default 16px root', () => {
    const availableWidth = threshold(16) - 1;
    expect(isWorkspaceConstrained(availableWidth, 16)).toBeTrue();
  });

  it('is not constrained exactly at the threshold (a strict less-than comparison)', () => {
    expect(isWorkspaceConstrained(threshold(16), 16)).toBeFalse();
  });

  it('scales with the root font size: the same width unconstrained at 16px is constrained at 20px', () => {
    const width = threshold(16) + 1;
    expect(isWorkspaceConstrained(width, 16)).toBeFalse();
    expect(isWorkspaceConstrained(width, 20)).toBeTrue();
  });

  it('matches the issue repro: a 900px viewport auto-collapses at the default 16px root', () => {
    const shellContentWidth = 900;
    expect(isWorkspaceConstrained(shellContentWidth, 16)).toBeTrue();
  });
});

const notificationCenterStub = {
  count: signal(0),
  hasNotifications: signal(false),
  hasActiveProgress: signal(false),
  badgeText: signal('0'),
};

const developerModeStub = {
  enabled: signal(false),
};

const apiStub = {
  connectionStateSignal: signal('connected'),
  // LocalizationService subscribes to host notifications when it is built.
  onNotification: () => EMPTY,
  getLocalization: () => Promise.resolve({}),
};

const secretApprovalsStub = {
  count: signal(0),
};

describe('NavigationService', () => {
  let service: NavigationService;

  isolateSidebarPreference();

  beforeEach(() => {
    notificationCenterStub.count.set(0);
    notificationCenterStub.hasNotifications.set(false);
    notificationCenterStub.hasActiveProgress.set(false);
    notificationCenterStub.badgeText.set('0');
    secretApprovalsStub.count.set(0);
    developerModeStub.enabled.set(false);
    apiStub.connectionStateSignal.set('connected');

    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        { provide: SecretApprovalService, useValue: secretApprovalsStub },
        { provide: DeveloperModeService, useValue: developerModeStub },
        { provide: ApiService, useValue: apiStub },
      ],
    });
    service = TestBed.inject(NavigationService);
  });

  // Stage 6 step 2: the sections of the EdSidebar design, in its order and groups.
  describe('sidebar entries', () => {
    const text = (key: string, params?: Record<string, unknown>): string =>
      TestBed.inject(LocalizationService).translateKey(key, params);
    const ids = (items: { id: string }[]): string[] => items.map(entry => entry.id);

    it('puts Deck, Integrations, Plugins and Devices in an untitled main group', () => {
      const [main] = service.mainNavGroups();

      expect(main.label).toBeUndefined();
      expect(ids(main.items)).toEqual(['deck', 'integrations', 'plugins', 'devices']);
    });

    it('puts Scripts, Automations, Variables and Library in a titled Tools group', () => {
      const tools = service.mainNavGroups()[1];

      expect(tools.label).toBe(text(AppStrings.Nav.Tools));
      expect(ids(tools.items)).toEqual(['scripts', 'automations', 'variables', 'library']);
    });

    it('has exactly the two groups, so nothing else is listed', () => {
      expect(service.mainNavGroups().length).toBe(2);
    });

    it('routes every entry that is a page, Plugins, Devices and Settings included', () => {
      const entries = service.mainNavGroups().flatMap(group => group.items);
      const byId = (id: string) => entries.find(entry => entry.id === id)!;

      expect(byId('deck').route).toBe('/deck');
      expect(byId('integrations').route).toBe('/integrations');
      expect(byId('scripts').route).toBe('/scripts');
      expect(byId('library').route).toBe('/library');
      expect(byId('plugins').route).toBe('/plugins');
      expect(byId('devices').route).toBe('/devices');
      expect(byId('devices').action).toBeUndefined();
    });

    it('lists Approvals last in Tools only while something waits, with an amber count and its label', () => {
      const tools = () => service.mainNavGroups()[1];
      expect(ids(tools().items)).not.toContain('approvals');

      secretApprovalsStub.count.set(3);

      const approvals = tools().items.at(-1)!;
      expect(approvals.id).toBe('approvals');
      expect(approvals.route).toBe('/approvals');
      expect(approvals.indicator).toBe('3');
      expect(approvals.indicatorLabel).toBe(text(AppStrings.Nav.Waiting, { count: 3 }));
      expect(approvals.tone).toBe('waiting');

      secretApprovalsStub.count.set(0);
      expect(ids(tools().items)).not.toContain('approvals');
    });

    it('caps a long Approvals count at 99+', () => {
      secretApprovalsStub.count.set(120);

      expect(service.mainNavGroups()[1].items.at(-1)!.indicator).toBe('99+');
    });

    it('disables Plugins without a connection and says why', () => {
      apiStub.connectionStateSignal.set('disconnected');

      const plugins = service.mainNavGroups()[0].items.find(entry => entry.id === 'plugins')!;
      expect(plugins.disabled).toBeTrue();
      expect(plugins.reason).toBe(text(AppStrings.Nav.Offline));
    });

    it('enables Plugins again once connected', () => {
      apiStub.connectionStateSignal.set('disconnected');
      apiStub.connectionStateSignal.set('connected');

      const plugins = service.mainNavGroups()[0].items.find(entry => entry.id === 'plugins')!;
      expect(plugins.disabled).toBeFalsy();
      expect(plugins.reason).toBeUndefined();
    });

    it('keeps the other entries enabled while offline', () => {
      apiStub.connectionStateSignal.set('disconnected');

      const others = service.mainNavGroups().flatMap(group => group.items).filter(entry => entry.id !== 'plugins');
      expect(others.every(entry => !entry.disabled)).toBeTrue();
    });

    it('pins Notifications as an action and Settings as a route in the footer', () => {
      const bottom = service.bottomNavItems();

      expect(ids(bottom)).toEqual(['notifications', 'settings']);
      expect(bottom.map(entry => entry.action)).toEqual(['open-notifications', undefined]);
      expect(bottom[1].route).toBe('/settings');
    });

    it('adds Development above Notifications only when developer tools are enabled', () => {
      developerModeStub.enabled.set(true);

      const bottom = service.bottomNavItems();
      expect(ids(bottom)).toEqual(['developer', 'notifications', 'settings']);
      expect(bottom[0].route).toBe('/developer');
      expect(bottom[0].label).toBe(text(AppStrings.Nav.Development));
      expect(bottom[0].tooltip).toBe(text(AppStrings.Nav.DeveloperTools));

      developerModeStub.enabled.set(false);
      expect(ids(service.bottomNavItems())).not.toContain('developer');
    });

    it('shows a neutral count on Notifications only when there are some', () => {
      const notifications = () => service.bottomNavItems().find(entry => entry.id === 'notifications')!;
      expect(notifications().indicator).toBeFalsy();

      notificationCenterStub.count.set(3);
      notificationCenterStub.hasNotifications.set(true);
      notificationCenterStub.badgeText.set('3');

      expect(notifications().indicator).toBe('3');
      expect(notifications().tone).toBe('neutral');
      expect(notifications().indicatorLabel).toBe(text(AppStrings.Nav.NewCount, { count: 3 }));
    });
  });

  it('is expanded by default when wide', () => {
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('collapses automatically when narrowing past the threshold', () => {
    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('expands again when widening back out', () => {
    service.setSpaceConstrained(true);
    service.setSpaceConstrained(false);
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('keeps a manual collapse across a narrow-then-wide resize cycle', () => {
    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeTrue();

    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();

    service.setSpaceConstrained(false);
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('lets a manual toggle expand the sidebar while constrained, and it stays expanded', () => {
    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();

    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeFalse();

    service.setSpaceConstrained(true);
    service.setSpaceConstrained(false);
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('clears the constraint override on a genuine constraint transition', () => {
    service.setSpaceConstrained(true);
    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeFalse();

    service.setSpaceConstrained(false);
    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('ignores a redundant setSpaceConstrained call with the same value', () => {
    service.setSpaceConstrained(true);
    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeFalse();

    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('lets a manual collapse while constrained survive the constraint clearing', () => {
    service.setSpaceConstrained(true);
    service.toggleSidebar();
    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeTrue();

    service.setSpaceConstrained(false);
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('closes the network panel when the notification panel opens', () => {
    service.toggleConnectionPanel();
    service.toggleNotificationPanel();

    expect(service.isNotificationPanelOpen()).toBeTrue();
    expect(service.isConnectionPanelOpen()).toBeFalse();
  });

  it('closes the notification panel when the network panel opens', () => {
    service.toggleNotificationPanel();
    service.toggleConnectionPanel();

    expect(service.isConnectionPanelOpen()).toBeTrue();
    expect(service.isNotificationPanelOpen()).toBeFalse();
  });

  it('closing a panel leaves the other one alone', () => {
    service.toggleNotificationPanel();
    service.toggleNotificationPanel();

    expect(service.isNotificationPanelOpen()).toBeFalse();
    expect(service.isConnectionPanelOpen()).toBeFalse();
  });
});

describe('NavigationService sidebar collapse persistence', () => {
  isolateSidebarPreference();

  function freshService(): NavigationService {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        { provide: SecretApprovalService, useValue: secretApprovalsStub },
        { provide: DeveloperModeService, useValue: developerModeStub },
        { provide: ApiService, useValue: apiStub },
      ],
    });
    return TestBed.inject(NavigationService);
  }

  it('a manual collapse survives a restart', () => {
    let service = freshService();
    expect(service.isSidebarCollapsed()).toBeFalse();

    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeTrue();

    service = freshService();
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('a manual expand survives a restart (guards the missing "0" write)', () => {
    let service = freshService();
    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeTrue();

    service = freshService();
    expect(service.isSidebarCollapsed()).toBeTrue();

    service.toggleSidebar();
    expect(service.isSidebarCollapsed()).toBeFalse();

    service = freshService();
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('responsive auto-collapse alone is never persisted', () => {
    let service = freshService();
    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();

    service = freshService();
    expect(service.isSidebarCollapsed()).toBeFalse();
  });

  it('a manual choice is not overwritten by a constraint cycle', () => {
    let service = freshService();
    service.toggleSidebar();
    service.setSpaceConstrained(true);
    service.setSpaceConstrained(false);
    expect(service.isSidebarCollapsed()).toBeTrue();

    service = freshService();
    expect(service.isSidebarCollapsed()).toBeTrue();
  });

  it('an unreadable persisted value falls back to expanded and does not throw', () => {
    localStorage.setItem(SIDEBAR_COLLAPSED_KEY, 'not-a-valid-value');

    let service: NavigationService | undefined;
    expect(() => (service = freshService())).not.toThrow();
    expect(service!.isSidebarCollapsed()).toBeFalse();
  });

  it('auto-collapse still works after a persisted expand', () => {
    localStorage.setItem(SIDEBAR_COLLAPSED_KEY, '0');

    const service = freshService();
    service.setSpaceConstrained(true);
    expect(service.isSidebarCollapsed()).toBeTrue();
  });
});
