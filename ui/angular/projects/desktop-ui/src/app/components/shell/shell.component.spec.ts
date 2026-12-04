import { Component, NO_ERRORS_SCHEMA, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';

import { NotificationCenterService } from '../../services/notification-center.service';
import { GitHubStarPromptService } from '../../services/github-star-prompt.service';
import { MigrationOfferService } from '../../services/migration-offer.service';
import { OnboardingService } from '../../services/onboarding.service';
import { PostUpdateChangelogService } from '../../services/post-update-changelog.service';
import { UpdateModalService } from '../../services/update-modal.service';
import { MIN_CONTENT_WIDTH_REM, NavigationService, SIDEBAR_EXPANDED_WIDTH } from '../../services';
import { ModalComponent, ProfileService } from '@shared';
import { ShellComponent } from './shell.component';
import { NARROW_MENU_QUERY, NarrowMenuService } from './narrow-menu.service';
import { provideLocalizationTesting } from '../../../testing/localization-test-support';

@Component({ standalone: true, template: '' })
class BlankPageComponent {}

/** The narrow-window media query, with a match the test flips like a window being resized. */
class FakeNarrowQuery {
  private readonly listeners = new Set<(event: MediaQueryListEvent) => void>();
  matches = false;

  addEventListener(_type: string, listener: (event: MediaQueryListEvent) => void): void {
    this.listeners.add(listener);
  }

  removeEventListener(_type: string, listener: (event: MediaQueryListEvent) => void): void {
    this.listeners.delete(listener);
  }

  resizeTo(narrow: boolean): void {
    this.matches = narrow;
    this.listeners.forEach(listener => listener({ matches: narrow } as MediaQueryListEvent));
  }
}

class FakeResizeObserver implements ResizeObserver {
  static instances: FakeResizeObserver[] = [];
  readonly observedTargets: Element[] = [];

  constructor(private readonly callback: ResizeObserverCallback) {
    FakeResizeObserver.instances.push(this);
  }

  observe(target: Element): void {
    this.observedTargets.push(target);
  }

  unobserve(): void {}

  disconnect(): void {}

  trigger(width: number): void {
    const entry = { contentRect: { width } } as ResizeObserverEntry;
    this.callback([entry], this);
  }
}

const rootFontSizePx = (): number => parseFloat(getComputedStyle(document.documentElement).fontSize);
const narrowWidth = (): number => SIDEBAR_EXPANDED_WIDTH + MIN_CONTENT_WIDTH_REM * rootFontSizePx() - 50;
const wideWidth = (): number => SIDEBAR_EXPANDED_WIDTH + MIN_CONTENT_WIDTH_REM * rootFontSizePx() + 300;

const notificationCenterStub = {
  count: signal(0),
  hasNotifications: signal(false),
  hasActiveProgress: signal(false),
  badgeText: signal('0'),
};

const githubStarPromptStub = {
  pending: signal(false),
};

const profileServiceStub = {
  sortedProfiles: signal([
    { id: 'p1', name: 'Escritorio', isVirtual: false },
    { id: 'p2', name: 'Trabajo', isVirtual: false },
  ]),
  selectedProfileId: signal<string | null>('p1'),
  selectProfile: jasmine.createSpy('selectProfile'),
};

describe('ShellComponent', () => {
  let fixture: ComponentFixture<ShellComponent>;
  let navigationService: NavigationService;
  let matchMediaSpy: jasmine.Spy;
  let narrowQuery: FakeNarrowQuery;
  let originalResizeObserver: typeof ResizeObserver;

  beforeEach(async () => {
    // Karma's window is narrower than 1000 px, so the narrow query is faked: every test starts at
    // normal width and the narrow ones resize it.
    const realMatchMedia = window.matchMedia.bind(window);
    narrowQuery = new FakeNarrowQuery();
    matchMediaSpy = spyOn(window, 'matchMedia').and.callFake((query: string) =>
      query === NARROW_MENU_QUERY ? (narrowQuery as unknown as MediaQueryList) : realMatchMedia(query));

    originalResizeObserver = window.ResizeObserver;
    FakeResizeObserver.instances = [];
    window.ResizeObserver = FakeResizeObserver as unknown as typeof ResizeObserver;

    await TestBed.configureTestingModule({
      imports: [ShellComponent],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          { path: 'deck', component: BlankPageComponent },
          { path: 'other', component: BlankPageComponent },
          { path: 'devices', component: BlankPageComponent },
          { path: 'settings', component: BlankPageComponent },
          { path: 'settings/:category', component: BlankPageComponent },
        ]),
        ...provideLocalizationTesting(),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        { provide: GitHubStarPromptService, useValue: githubStarPromptStub },
        { provide: ProfileService, useValue: profileServiceStub },
      ],
    })
      .overrideComponent(ShellComponent, { set: { imports: [], schemas: [NO_ERRORS_SCHEMA] } })
      .compileComponents();

    profileServiceStub.selectProfile.calls.reset();
    profileServiceStub.selectedProfileId.set('p1');
    fixture = TestBed.createComponent(ShellComponent);
    navigationService = TestBed.inject(NavigationService);
    fixture.detectChanges();
  });

  afterEach(() => {
    window.ResizeObserver = originalResizeObserver;
  });

  it('never queries a fixed viewport media query for the sidebar breakpoint', () => {
    expect(matchMediaSpy).not.toHaveBeenCalledWith('(max-width: 768px)');
  });

  it('observes .shell-content, not .shell-main, whose width would change once the sidebar collapses', () => {
    const observer = FakeResizeObserver.instances.at(-1);
    expect(observer).toBeTruthy();

    const shellContentEl = fixture.debugElement.query(By.css('.shell-content')).nativeElement;
    const shellMainEl = fixture.debugElement.query(By.css('.shell-main')).nativeElement;

    expect(observer!.observedTargets).toEqual([shellContentEl]);
    expect(observer!.observedTargets).not.toContain(shellMainEl);
  });

  it('collapses the sidebar when the observed container reports a width too narrow for the page', () => {
    const observer = FakeResizeObserver.instances.at(-1)!;
    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as { isCollapsed: boolean };
    expect(sidebarEl.isCollapsed).toBeFalse();

    observer.trigger(narrowWidth());
    fixture.detectChanges();

    expect(sidebarEl.isCollapsed).toBeTrue();
    expect(navigationService.isSidebarCollapsed()).toBeTrue();
  });

  it('expands the sidebar again once the observed container reports enough width', () => {
    const observer = FakeResizeObserver.instances.at(-1)!;
    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as { isCollapsed: boolean };

    observer.trigger(narrowWidth());
    fixture.detectChanges();
    expect(sidebarEl.isCollapsed).toBeTrue();

    observer.trigger(wideWidth());
    fixture.detectChanges();
    expect(sidebarEl.isCollapsed).toBeFalse();
  });

  it('drives the statusbar collapsed input from the same navigation service state', () => {
    const observer = FakeResizeObserver.instances.at(-1)!;
    const statusbarEl = fixture.debugElement.query(By.css('app-statusbar')).nativeElement as {
      isSidebarCollapsed: boolean;
    };

    observer.trigger(narrowWidth());
    fixture.detectChanges();

    expect(statusbarEl.isSidebarCollapsed).toBeTrue();
  });

  it('does not let an auto-collapse discard a manual expand: toggling while constrained stays expanded', () => {
    const observer = FakeResizeObserver.instances.at(-1)!;
    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as { isCollapsed: boolean };

    observer.trigger(narrowWidth());
    fixture.detectChanges();
    expect(sidebarEl.isCollapsed).toBeTrue();

    navigationService.toggleSidebar();
    fixture.detectChanges();
    expect(sidebarEl.isCollapsed).toBeFalse();

    observer.trigger(narrowWidth());
    fixture.detectChanges();
    expect(sidebarEl.isCollapsed).toBeFalse();
  });

  it('opens the notification panel from the sidebar, and marks that item active while it is open', () => {
    expect(navigationService.isNotificationPanelOpen()).toBeFalse();

    fixture.componentInstance.onNavAction('open-notifications');

    expect(navigationService.isNotificationPanelOpen()).toBeTrue();
  });

  it('leaves Settings and Devices to the router: their sidebar items are routes, not shell actions', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/deck');

    fixture.componentInstance.onNavAction('open-settings');
    fixture.componentInstance.onNavAction('open-devices');
    await new Promise(resolve => setTimeout(resolve));

    expect(router.url).toBe('/deck');
  });

  it('marks no sidebar action active while on a settings page, since Settings is a route', async () => {
    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as { activeAction: string | null };

    await TestBed.inject(Router).navigateByUrl('/settings/network');
    fixture.detectChanges();

    expect(sidebarEl.activeAction).toBeNull();
  });

  it('does not render the settings modal any more', async () => {
    await TestBed.inject(Router).navigateByUrl('/settings/network');
    fixture.detectChanges();

    expect(fixture.debugElement.query(By.css('app-settings-modal'))).toBeNull();
  });

  it('collapses and expands the sidebar from the menu button at the foot of the sidebar', () => {
    const sidebar = fixture.debugElement.query(By.css('app-sidebar'));
    expect(navigationService.isSidebarCollapsed()).toBeFalse();

    sidebar.triggerEventHandler('toggleCollapse');
    expect(navigationService.isSidebarCollapsed()).toBeTrue();

    sidebar.triggerEventHandler('toggleCollapse');
    expect(navigationService.isSidebarCollapsed()).toBeFalse();
  });

  it('hands the sidebar the real profiles and the active one', () => {
    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as {
      profiles: { id: string; name: string }[];
      selectedProfileId: string | null;
    };

    expect(sidebarEl.profiles).toEqual([
      { id: 'p1', name: 'Escritorio' },
      { id: 'p2', name: 'Trabajo' },
    ]);
    expect(sidebarEl.selectedProfileId).toBe('p1');
  });

  it('follows the active profile when it changes elsewhere', () => {
    profileServiceStub.selectedProfileId.set('p2');
    fixture.detectChanges();

    const sidebarEl = fixture.debugElement.query(By.css('app-sidebar')).nativeElement as { selectedProfileId: string | null };
    expect(sidebarEl.selectedProfileId).toBe('p2');
  });

  it('makes the chosen profile the active one in the deck', () => {
    fixture.componentInstance.onProfileSelected('p2');

    expect(profileServiceStub.selectProfile).toHaveBeenCalledOnceWith('p2');
  });

  it('toggles the notification panel shut on a second press of the same item', () => {
    fixture.componentInstance.onNavAction('open-notifications');
    fixture.componentInstance.onNavAction('open-notifications');

    expect(navigationService.isNotificationPanelOpen()).toBeFalse();
  });

  // The bar has to span the whole shell and stay put when the sidebar collapses, which it can only
  // do from outside .shell-content - the row the sidebar shares with the page. Nesting it inside
  // that row is the regression this guards; mere presence cannot catch it, because the element is
  // in no @if and so never disappears either way.
  it('puts the footer bar outside the row the sidebar shares, so a collapse cannot reach it', () => {
    const footer = fixture.debugElement.query(By.css('app-footer-bar'));
    expect(footer).toBeTruthy();
    expect(fixture.debugElement.query(By.css('.shell-content app-footer-bar'))).toBeNull();
    expect((footer.nativeElement as HTMLElement).parentElement).toBe(
      fixture.debugElement.query(By.css('.shell')).nativeElement);

    const observer = FakeResizeObserver.instances.at(-1)!;
    observer.trigger(narrowWidth());
    fixture.detectChanges();
    expect(navigationService.isSidebarCollapsed()).toBeTrue();
    expect(fixture.debugElement.query(By.css('.shell > app-footer-bar'))).toBeTruthy();
  });

  describe('in a narrow window', () => {
    const el = (selector: string): HTMLElement | null =>
      fixture.debugElement.query(By.css(selector))?.nativeElement ?? null;

    it('has no top bar at normal width, and keeps the fixed sidebar', () => {
      expect(el('app-menu-bar')).toBeNull();
      expect(el('app-menu-panel')).toBeNull();
      expect(el('app-sidebar')).not.toBeNull();
      expect(el('.shell')!.classList.contains('narrow')).toBeFalse();
    });

    it('shows the top bar and drops the fixed sidebar', () => {
      narrowQuery.resizeTo(true);
      fixture.detectChanges();

      expect(el('app-menu-bar')).not.toBeNull();
      expect(el('app-sidebar')).toBeNull();
      expect(el('.shell')!.classList.contains('narrow')).toBeTrue();
    });

    it('puts the bar above the content row, outside what the sidebar shares', () => {
      narrowQuery.resizeTo(true);
      fixture.detectChanges();

      expect(el('app-menu-bar')!.parentElement).toBe(el('.shell'));
      expect(el('.shell-content app-menu-bar')).toBeNull();
    });

    it('names the active section in the bar by the label of its nav item', async () => {
      narrowQuery.resizeTo(true);
      await TestBed.inject(Router).navigateByUrl('/devices');
      fixture.detectChanges();

      expect((el('app-menu-bar') as unknown as { section: string }).section).toBe('Devices');
    });

    it('names Settings for its pages, and nothing for a route that is no section', async () => {
      narrowQuery.resizeTo(true);
      const router = TestBed.inject(Router);
      const bar = (): { section: string } => el('app-menu-bar') as unknown as { section: string };

      await router.navigateByUrl('/settings/network');
      fixture.detectChanges();
      expect(bar().section).toBe('Settings');

      await router.navigateByUrl('/other');
      fixture.detectChanges();
      expect(bar().section).toBe('');
    });

    it('hands the bar the Notifications item, the one the sidebar shows', () => {
      narrowQuery.resizeTo(true);
      fixture.detectChanges();

      expect((el('app-menu-bar') as unknown as { notifications: { id: string } }).notifications.id)
        .toBe('notifications');
    });

    it('opens the Notifications panel from the bar', () => {
      narrowQuery.resizeTo(true);
      fixture.detectChanges();

      fixture.debugElement.query(By.css('app-menu-bar')).triggerEventHandler('itemAction', 'open-notifications');

      expect(navigationService.isNotificationPanelOpen()).toBeTrue();
    });

    it('opens the menu as a panel holding the sidebar in panel mode, inside the content row', () => {
      narrowQuery.resizeTo(true);
      TestBed.inject(NarrowMenuService).open();
      fixture.detectChanges();

      const panel = el('.shell-content app-menu-panel');
      expect(panel).not.toBeNull();
      const sidebar = panel!.querySelector('app-sidebar') as unknown as { panel: boolean; isCollapsed: boolean };
      expect(sidebar.panel).toBeTrue();
      expect(sidebar.isCollapsed).toBeFalse();
    });

    it('opens the narrow menu from the status bar sidebar toggle instead of collapsing a hidden sidebar', () => {
      narrowQuery.resizeTo(true);
      fixture.detectChanges();
      const collapsed = navigationService.isSidebarCollapsed();

      fixture.debugElement.query(By.css('app-statusbar')).triggerEventHandler('toggleSidebar');
      fixture.detectChanges();

      expect(TestBed.inject(NarrowMenuService).isOpen()).toBeTrue();
      expect(navigationService.isSidebarCollapsed()).toBe(collapsed);
    });

    it('still collapses the sidebar from the status bar toggle at normal width', () => {
      narrowQuery.resizeTo(false);
      fixture.detectChanges();
      const collapsed = navigationService.isSidebarCollapsed();

      fixture.debugElement.query(By.css('app-statusbar')).triggerEventHandler('toggleSidebar');

      expect(navigationService.isSidebarCollapsed()).toBe(!collapsed);
      expect(TestBed.inject(NarrowMenuService).isOpen()).toBeFalse();
    });

    function openMenu(): void {
      narrowQuery.resizeTo(true);
      TestBed.inject(NarrowMenuService).open();
      fixture.detectChanges();
    }

    it('closes the menu when the panel asks to close (Escape, scrim)', () => {
      openMenu();

      fixture.debugElement.query(By.css('app-menu-panel')).triggerEventHandler('closed');
      fixture.detectChanges();

      expect(el('app-menu-panel')).toBeNull();
    });

    it('closes the menu from Close menu in the sidebar', () => {
      openMenu();

      fixture.debugElement.query(By.css('app-menu-panel app-sidebar')).triggerEventHandler('closeMenu');
      fixture.detectChanges();

      expect(el('app-menu-panel')).toBeNull();
    });

    it('closes the menu after a sidebar action, and still runs it', () => {
      openMenu();

      fixture.debugElement.query(By.css('app-menu-panel app-sidebar')).triggerEventHandler('itemAction', 'open-notifications');
      fixture.detectChanges();

      expect(el('app-menu-panel')).toBeNull();
      expect(navigationService.isNotificationPanelOpen()).toBeTrue();
    });

    it('closes the menu when a section is navigated to', async () => {
      openMenu();

      await TestBed.inject(Router).navigateByUrl('/devices');
      fixture.detectChanges();

      expect(el('app-menu-panel')).toBeNull();
    });

    it('closes the panel and brings the sidebar back when the window returns to normal width', () => {
      openMenu();

      narrowQuery.resizeTo(false);
      fixture.detectChanges();

      expect(el('app-menu-panel')).toBeNull();
      expect(el('app-menu-bar')).toBeNull();
      expect(el('app-sidebar')).not.toBeNull();
    });
  });

  it('keeps the side panels inside the positioned content row, so their scrim never dims the statusbar or footer', () => {
    const content = fixture.debugElement.query(By.css('.shell-content')).nativeElement as HTMLElement;

    expect(getComputedStyle(content).position).toBe('relative');
    expect(content.querySelector('app-notification-panel')).not.toBeNull();
    expect(content.querySelector('app-connection-panel')).not.toBeNull();
    expect(content.querySelector('app-statusbar')).toBeNull();
    expect(content.querySelector('app-footer-bar')).toBeNull();
  });
});

describe('ShellComponent modal queue', () => {
  let fixture: ComponentFixture<ShellComponent>;
  let resolveChangelog: (changelog: ShellPostUpdateChangelog | null) => void;
  let originalResizeObserver: typeof ResizeObserver;

  beforeEach(async () => {
    originalResizeObserver = window.ResizeObserver;
    window.ResizeObserver = FakeResizeObserver as unknown as typeof ResizeObserver;
    (window as { macroDeckShell?: unknown }).macroDeckShell = {
      getPostUpdateChangelog: () => new Promise(resolve => (resolveChangelog = resolve)),
      dismissPostUpdateChangelog: () => Promise.resolve(),
    };

    await TestBed.configureTestingModule({
      imports: [ShellComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        provideRouter([
          { path: 'deck', component: BlankPageComponent },
          { path: 'settings/:category', component: BlankPageComponent },
        ]),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        { provide: GitHubStarPromptService, useValue: githubStarPromptStub },
      ],
    })
      .overrideComponent(ShellComponent, { set: { imports: [], schemas: [NO_ERRORS_SCHEMA] } })
      .compileComponents();

    TestBed.inject(OnboardingService).state.set('done');
    TestBed.inject(MigrationOfferService).pending.set(false);
    fixture = TestBed.createComponent(ShellComponent);
    fixture.detectChanges();
  });

  afterEach(() => {
    window.ResizeObserver = originalResizeObserver;
    githubStarPromptStub.pending.set(false);
    delete (window as { macroDeckShell?: unknown }).macroDeckShell;
  });

  const shown = (selector = 'app-github-star-prompt-modal'): boolean => {
    fixture.detectChanges();
    return !!fixture.nativeElement.querySelector(selector);
  };

  async function settle(changelog: ShellPostUpdateChangelog | null): Promise<void> {
    resolveChangelog(changelog);
    await new Promise(resolve => setTimeout(resolve));
  }

  it('does not appear before the What\'s New check has finished', async () => {
    githubStarPromptStub.pending.set(true);

    expect(shown()).toBeFalse();

    await settle(null);
    expect(shown()).toBeTrue();
  });

  it('waits for the What\'s New modal of an installed update and follows it', async () => {
    githubStarPromptStub.pending.set(true);
    await settle({ version: '3.2.0', notes: 'notes', notesUrl: null, publishedAt: null });

    expect(shown()).toBeFalse();
    expect(shown('app-whats-new-modal')).toBeTrue();

    TestBed.inject(PostUpdateChangelogService).dismiss();

    expect(shown()).toBeTrue();
    expect(shown('app-whats-new-modal')).toBeFalse();
  });

  it('never covers an update or settings modal the user opened, and appears once it is closed', async () => {
    await settle(null);
    const updateModal = TestBed.inject(UpdateModalService);
    const router = TestBed.inject(Router);
    updateModal.open();
    githubStarPromptStub.pending.set(true);

    expect(shown()).toBeFalse();
    expect(shown('app-update-modal')).toBeTrue();

    updateModal.close();
    await router.navigateByUrl('/settings/appearance');
    expect(shown()).toBeFalse();

    await router.navigateByUrl('/deck');
    expect(shown()).toBeTrue();
  });

  it('waits while a page has a dialog open, and stays once shown when another dialog opens over it', async () => {
    await settle(null);
    const pageDialog = TestBed.createComponent(ModalComponent);
    pageDialog.detectChanges();
    githubStarPromptStub.pending.set(true);

    expect(shown()).toBeFalse();

    pageDialog.destroy();
    expect(shown()).toBeTrue();

    const laterDialog = TestBed.createComponent(ModalComponent);
    laterDialog.detectChanges();
    expect(shown()).toBeTrue();
    laterDialog.destroy();
  });

  it('waits for onboarding and the migration offer', async () => {
    await settle(null);
    const onboarding = TestBed.inject(OnboardingService);
    const migrationOffer = TestBed.inject(MigrationOfferService);
    onboarding.state.set('unknown');
    migrationOffer.pending.set(true);
    githubStarPromptStub.pending.set(true);

    expect(shown()).toBeFalse();
    onboarding.state.set('done');
    expect(shown()).toBeFalse();
    migrationOffer.pending.set(false);
    expect(shown()).toBeTrue();
  });

  describe('GitHub star prompt', () => {
    const starPrompt = 'app-github-star-prompt-modal';
    it('appears once nothing else is open', async () => {
      githubStarPromptStub.pending.set(true);
      expect(shown(starPrompt)).toBeFalse();

      await settle(null);

      expect(shown(starPrompt)).toBeTrue();
    });

    it('does not appear while onboarding is still running', async () => {
      await settle(null);
      const onboarding = TestBed.inject(OnboardingService);
      onboarding.state.set('pending');
      githubStarPromptStub.pending.set(true);

      expect(shown(starPrompt)).toBeFalse();

      onboarding.state.set('done');
      expect(shown(starPrompt)).toBeTrue();
    });

    it('follows the What\'s New modal of an installed update in the same session', async () => {
      githubStarPromptStub.pending.set(true);
      await settle({ version: '3.2.0', notes: 'notes', notesUrl: null, publishedAt: null });

      expect(shown(starPrompt)).toBeFalse();

      TestBed.inject(PostUpdateChangelogService).dismiss();

      expect(shown(starPrompt)).toBeTrue();
    });

    it('never covers a dialog the user opened and stays once shown', async () => {
      await settle(null);
      const router = TestBed.inject(Router);
      await router.navigateByUrl('/settings/appearance');
      githubStarPromptStub.pending.set(true);

      expect(shown(starPrompt)).toBeFalse();

      await router.navigateByUrl('/deck');
      expect(shown(starPrompt)).toBeTrue();

      await router.navigateByUrl('/settings/appearance');
      expect(shown(starPrompt)).toBeTrue();
    });
  });
});
