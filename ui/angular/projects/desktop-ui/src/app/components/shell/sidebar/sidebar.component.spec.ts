import { Component, provideZonelessChangeDetection, signal, ChangeDetectionStrategy } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { EMPTY } from 'rxjs';
import { provideRouter, Router } from '@angular/router';
import { By } from '@angular/platform-browser';
import { RouterTestingHarness } from '@angular/router/testing';
import { AppStrings } from '@macro-deck/runtime';
import { ApiService, LocalizationService, ProfileService } from '@shared';
import { DeveloperModeService } from '../../../services/developer-mode.service';
import { SecretApprovalService } from '../../../services/secret-approval.service';
import { NotificationCenterService } from '../../../services/notification-center.service';

import { SidebarComponent, SidebarProfile } from './sidebar.component';
import { NewProfileDialogComponent } from './new-profile-dialog/new-profile-dialog.component';
import { TooltipDirective } from '../../overlay/tooltip/tooltip.directive';
import { NavigationService, SidebarNavGroup, SidebarNavItem as NavItem } from '../../../services';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

@Component({ standalone: true, template: '', changeDetection: ChangeDetectionStrategy.Eager })
class BlankPageComponent {}

const notificationCenterStub = {
  count: signal(0),
  hasNotifications: signal(false),
  hasActiveProgress: signal(false),
  badgeText: signal('0'),
};

const navigationStubs = [
  { provide: ApiService, useValue: { connectionStateSignal: signal('connected'), onNotification: () => EMPTY, getLocalization: () => Promise.resolve({}) } },
  { provide: DeveloperModeService, useValue: { enabled: signal(false) } },
  { provide: SecretApprovalService, useValue: { count: signal(0) } },
];

describe('SidebarComponent', () => {
  let fixture: ComponentFixture<SidebarComponent>;

  function item(id: string): NavItem {
    return { id, label: id, icon: 'grid', route: `/${id}` };
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SidebarComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        provideRouter([]),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(SidebarComponent);
  });

  function setGroups(groups: NavItem[][]): void {
    fixture.componentRef.setInput('mainItemGroups', groups.map(items => ({ items })));
    fixture.componentRef.setInput('bottomItems', []);
    fixture.detectChanges();
  }

  it('renders every item of every group', () => {
    setGroups([[item('deck')], [item('scripts'), item('automations')]]);

    const items = fixture.nativeElement.querySelectorAll('.sidebar-main app-nav-item');
    expect(items.length).toBe(3);
  });

  it('separates the groups with one divider between each pair, never a trailing one', () => {
    setGroups([[item('deck')], [item('scripts')], [item('store')]]);

    const dividers = fixture.nativeElement.querySelectorAll('.sidebar-main .sidebar-divider');
    expect(dividers.length).toBe(2);
  });

  it('renders no divider for a single group', () => {
    setGroups([[item('deck'), item('scripts')]]);

    expect(fixture.nativeElement.querySelectorAll('.sidebar-main .sidebar-divider').length).toBe(0);
  });

  it('titles a group that has a label and leaves an unlabeled one bare', () => {
    fixture.componentRef.setInput('mainItemGroups', [
      { items: [item('deck')] },
      { label: 'Tools', items: [item('scripts')] },
    ]);
    fixture.componentRef.setInput('bottomItems', []);
    fixture.detectChanges();

    const titles = Array.from<HTMLElement>(fixture.nativeElement.querySelectorAll('.sidebar-group-title'));
    expect(titles.map(title => title.textContent?.trim())).toEqual(['Tools']);
  });

  it('draws the footer items in order with the menu button last', () => {
    fixture.componentRef.setInput('mainItemGroups', [{ items: [item('deck')] }]);
    fixture.componentRef.setInput('bottomItems', [
      { id: 'notifications', label: 'Notifications', icon: 'bell', action: 'open-notifications' },
      { id: 'settings', label: 'Settings', icon: 'settings', action: 'open-settings' },
    ]);
    fixture.detectChanges();

    const labels = Array.from<HTMLElement>(fixture.nativeElement.querySelectorAll('.sidebar-bottom .nav-label'))
      .map(label => label.textContent?.trim());
    const collapse = TestBed.inject(LocalizationService).translateKey(AppStrings.Nav.CollapseMenu);
    expect(labels).toEqual(['Notifications', 'Settings', collapse]);
  });

  it('asks to collapse from the menu button and labels it Expand while collapsed', () => {
    const text = (key: string): string => TestBed.inject(LocalizationService).translateKey(key);
    let toggles = 0;
    fixture.componentInstance.toggleCollapse.subscribe(() => toggles++);
    fixture.componentRef.setInput('mainItemGroups', [{ items: [item('deck')] }]);
    fixture.componentRef.setInput('bottomItems', []);
    fixture.detectChanges();
    const button = (): HTMLButtonElement => fixture.nativeElement.querySelector('.sidebar-bottom button.nav-item');

    expect(button().textContent).toContain(text(AppStrings.Nav.CollapseMenu));
    button().click();
    expect(toggles).toBe(1);

    fixture.componentRef.setInput('isCollapsed', true);
    fixture.detectChanges();
    expect(button().getAttribute('aria-label')).toBe(text(AppStrings.Nav.ExpandMenu));
    button().click();
    expect(toggles).toBe(2);
  });

  it('as a panel, ends the footer with Close menu instead of Collapse menu and asks to close', () => {
    const text = (key: string): string => TestBed.inject(LocalizationService).translateKey(key);
    let closes = 0;
    let toggles = 0;
    fixture.componentInstance.closeMenu.subscribe(() => closes++);
    fixture.componentInstance.toggleCollapse.subscribe(() => toggles++);
    fixture.componentRef.setInput('panel', true);
    fixture.componentRef.setInput('mainItemGroups', [{ items: [item('deck')] }]);
    fixture.componentRef.setInput('bottomItems', []);
    fixture.detectChanges();
    const button = fixture.nativeElement.querySelector('.sidebar-bottom button.nav-item') as HTMLButtonElement;

    expect(button.textContent).toContain(text(AppStrings.Nav.CloseMenu));
    expect(fixture.nativeElement.textContent).not.toContain(text(AppStrings.Nav.CollapseMenu));
    expect(button.querySelector('.icon-x')).not.toBeNull();
    button.click();
    expect(closes).toBe(1);
    expect(toggles).toBe(0);
  });

  it('relays the action of a main item and marks it active while it is the active action', () => {
    const emitted: string[] = [];
    fixture.componentInstance.itemAction.subscribe(id => emitted.push(id));
    fixture.componentRef.setInput('mainItemGroups', [
      { items: [{ id: 'devices', label: 'Devices', icon: 'device-phone', action: 'open-devices' }] },
    ]);
    fixture.componentRef.setInput('bottomItems', []);
    fixture.detectChanges();
    const devices = (): HTMLButtonElement => fixture.nativeElement.querySelector('.sidebar-main button.nav-item');

    devices().click();
    expect(emitted).toEqual(['open-devices']);
    expect(devices().classList).not.toContain('active');

    fixture.componentRef.setInput('activeAction', 'open-devices');
    fixture.detectChanges();
    expect(devices().classList).toContain('active');
  });
});

describe('sidebar profiles', () => {
  let fixture: ComponentFixture<SidebarComponent>;
  let harness: RouterTestingHarness;

  const profiles: SidebarProfile[] = [
    { id: 'p1', name: 'Escritorio' },
    { id: 'p2', name: 'Trabajo' },
    { id: 'p3', name: 'Stream' },
  ];

  const rows = (): HTMLElement[] => Array.from(fixture.nativeElement.querySelectorAll('.profile-row'));
  const createProfile = jasmine.createSpy('createProfile').and.resolveTo({ success: true });
  const newProfileButton = (): HTMLButtonElement | null =>
    fixture.nativeElement.querySelector('.sidebar-profiles-header button');
  const newProfileLabel = (): string => TestBed.inject(LocalizationService).translateKey(AppStrings.Nav.NewProfile);

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SidebarComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        provideRouter([
          { path: 'deck', component: BlankPageComponent },
          { path: 'scripts', component: BlankPageComponent },
        ]),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        { provide: ProfileService, useValue: { createProfile } },
      ],
    }).compileComponents();

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/deck');
    fixture = TestBed.createComponent(SidebarComponent);
    fixture.componentRef.setInput('mainItemGroups', [{ items: [item('deck'), item('integrations')] }]);
    fixture.componentRef.setInput('bottomItems', []);
    fixture.componentRef.setInput('profiles', profiles);
    fixture.componentRef.setInput('selectedProfileId', 'p2');
  });

  it('lists one row per profile, in the order given, by name', () => {
    fixture.detectChanges();

    expect(rows().map(row => row.textContent?.trim())).toEqual(['Escritorio', 'Trabajo', 'Stream']);
  });

  it('marks only the selected profile', () => {
    fixture.detectChanges();

    expect(rows().map(row => row.getAttribute('aria-current'))).toEqual([null, 'true', null]);
    expect(rows().map(row => row.classList.contains('selected'))).toEqual([false, true, false]);
  });

  it('follows the selection when it changes', () => {
    fixture.detectChanges();
    fixture.componentRef.setInput('selectedProfileId', 'p3');
    fixture.detectChanges();

    expect(rows().map(row => row.getAttribute('aria-current'))).toEqual([null, null, 'true']);
  });

  it('emits the chosen profile id when a row is clicked', () => {
    const emitted: string[] = [];
    fixture.componentInstance.profileSelected.subscribe(id => emitted.push(id));
    fixture.detectChanges();

    rows()[2].click();

    expect(emitted).toEqual(['p3']);
  });

  it('shows no profile list while the sidebar is collapsed', () => {
    fixture.componentRef.setInput('isCollapsed', true);
    fixture.detectChanges();

    expect(rows().length).toBe(0);
  });

  it('shows no profile list when there are no profiles', () => {
    fixture.componentRef.setInput('profiles', []);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.sidebar-profiles-list')).toBeNull();
  });

  it('shows no profile list while another page is open and brings it back on Deck', async () => {
    fixture.detectChanges();
    expect(rows().length).toBe(3);

    await harness.navigateByUrl('/scripts');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.sidebar-profiles')).toBeNull();

    await harness.navigateByUrl('/deck');
    fixture.detectChanges();
    expect(rows().length).toBe(3);
  });

  it('keeps the profile list right under the Deck entry', () => {
    fixture.detectChanges();

    const deck = fixture.nativeElement.querySelector('.sidebar-main app-nav-item') as HTMLElement;
    expect(deck.nextElementSibling?.classList).toContain('sidebar-profiles');
    expect(fixture.nativeElement.querySelectorAll('.sidebar-profiles').length).toBe(1);
  });

  it('heads the tree with Profiles and an icon button New profile on its right', () => {
    fixture.detectChanges();

    const header = fixture.nativeElement.querySelector('.sidebar-profiles-header') as HTMLElement;
    const label = header.querySelector('.sidebar-profiles-label') as HTMLElement;
    const button = newProfileButton();
    expect(label.textContent?.trim()).toBe(TestBed.inject(LocalizationService).translateKey(AppStrings.Nav.Profiles));
    expect(button?.getAttribute('aria-label')).toBe(newProfileLabel());
    expect(button?.classList).not.toContain('nav-item');
    expect(button?.textContent?.trim()).toBe('');
    expect(button?.querySelector('.icon-plus')).not.toBeNull();
    expect(label.compareDocumentPosition(button!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(header.nextElementSibling?.classList).toContain('sidebar-profiles-list');
  });

  it('gives the New profile button the same name as a tooltip', () => {
    fixture.detectChanges();

    const tooltip = fixture.debugElement.query(By.css('.sidebar-profiles-header button')).injector.get(TooltipDirective);
    expect(tooltip.sharedTooltip).toBe(newProfileLabel());
  });

  it('sizes the New profile button as a 32px icon button', () => {
    fixture.detectChanges();

    const rect = newProfileButton()!.getBoundingClientRect();
    expect(rect.width).toBe(32);
    expect(rect.height).toBe(32);
  });

  it('offers New profile even before the first profile exists, under the Profiles heading', () => {
    fixture.componentRef.setInput('profiles', []);
    fixture.detectChanges();

    expect(newProfileButton()).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.sidebar-profiles-label')).not.toBeNull();
  });

  it('hides New profile while another page is open and brings it back on Deck', async () => {
    fixture.detectChanges();

    await harness.navigateByUrl('/scripts');
    fixture.detectChanges();
    expect(newProfileButton()).toBeNull();

    await harness.navigateByUrl('/deck');
    fixture.detectChanges();
    expect(newProfileButton()).not.toBeNull();
  });

  it('keeps New profile as the icon button, without the heading text, while the sidebar is collapsed', () => {
    fixture.componentRef.setInput('isCollapsed', true);
    fixture.detectChanges();

    expect(rows().length).toBe(0);
    expect(fixture.nativeElement.querySelector('.sidebar-profiles-label')).toBeNull();
    expect(newProfileButton()?.getAttribute('aria-label')).toBe(newProfileLabel());
  });

  it('opens the new profile dialog from the button and not before', () => {
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-new-profile-dialog')).toBeNull();

    newProfileButton()?.click();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('app-new-profile-dialog')).not.toBeNull();
  });

  it('closes the dialog and puts the focus back on New profile when it finishes', () => {
    fixture.detectChanges();
    newProfileButton()?.click();
    fixture.detectChanges();
    const dialog = fixture.debugElement.query(By.directive(NewProfileDialogComponent));

    dialog.componentInstance.closed.emit();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('app-new-profile-dialog')).toBeNull();
    expect(document.activeElement).toBe(newProfileButton());
  });
});

describe('sidebar Deck entry', () => {
  it('is active while the route is /deck and not on another route', async () => {
    const BlankComponent = BlankPageComponent;

    TestBed.configureTestingModule({
      imports: [SidebarComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        provideRouter([
          { path: 'deck', component: BlankComponent },
          { path: 'scripts', component: BlankComponent },
        ]),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        ...navigationStubs,
      ],
    });

    const harness = await RouterTestingHarness.create();
    const fixture = TestBed.createComponent(SidebarComponent);
    fixture.componentRef.setInput('mainItemGroups', [{ items: [item('deck')] }]);
    fixture.detectChanges();
    const deck = (): HTMLElement => fixture.nativeElement.querySelector('.nav-item');

    await harness.navigateByUrl('/deck');
    fixture.detectChanges();
    expect(deck().classList.contains('active')).toBeTrue();
    expect(deck().getAttribute('aria-current')).toBe('page');

    await harness.navigateByUrl('/scripts');
    fixture.detectChanges();
    expect(deck().classList.contains('active')).toBeFalse();
    expect(deck().hasAttribute('aria-current')).toBeFalse();
    expect(TestBed.inject(Router).url).toBe('/scripts');
  });
});

function item(id: string): NavItem {
  return { id, label: id, icon: 'grid', route: `/${id}` };
}

describe('NavigationService main groups', () => {
  let service: NavigationService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        NavigationService,
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        ...navigationStubs,
      ],
    });
    service = TestBed.inject(NavigationService);
  });

  it('uses the local source revision as the Development version label', () => {
    service.setAppVersion('3.0.0', false, true, 'abc1234');

    expect(service.versionLabel()).toBe('dev/abc1234');

    service.setAppVersion('3.0.0-beta.42', true, false);
    expect(service.versionLabel()).toBe('3.0.0-beta.42');
  });
});

@Component({
  standalone: true,
  imports: [SidebarComponent],
  template: `
    <div class="host" [style.height.px]="height">
      <app-sidebar
        [isCollapsed]="collapsed"
        [mainItemGroups]="groups"
        [bottomItems]="bottom"
        [profiles]="profiles"></app-sidebar>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: ['.host { display: flex; }'],
})
class SidebarHostComponent {
  collapsed = false;
  height = 600;
  groups: SidebarNavGroup[] = [];
  bottom: NavItem[] = [];
  profiles: SidebarProfile[] = [];
}

describe('sidebar geometry', () => {
  const NAV_ITEM_HEIGHT = 44;
  let nav: NavigationService;

  beforeEach(() => {
    document.documentElement.style.removeProperty('font-size');
    document.documentElement.style.setProperty('--transition-slow', '0s');

    TestBed.configureTestingModule({
      imports: [SidebarHostComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        provideRouter([{ path: 'deck', component: BlankPageComponent }]),
        { provide: NotificationCenterService, useValue: notificationCenterStub },
        ...navigationStubs,
      ],
    });
    nav = TestBed.inject(NavigationService);
  });

  afterEach(() => document.documentElement.style.removeProperty('--transition-slow'));

  function render(collapsed: boolean, height = 600, profiles: SidebarProfile[] = []): ComponentFixture<SidebarHostComponent> {
    const fixture = TestBed.createComponent(SidebarHostComponent);
    Object.assign(fixture.componentInstance, {
      collapsed,
      height,
      groups: nav.mainNavGroups(),
      bottom: nav.bottomNavItems(),
      profiles,
    });
    fixture.detectChanges();
    return fixture;
  }

  function itemsOf(fixture: ComponentFixture<SidebarHostComponent>): HTMLElement[] {
    return Array.from(fixture.nativeElement.querySelectorAll('.nav-item'));
  }

  function railOf(fixture: ComponentFixture<SidebarHostComponent>): DOMRect {
    return (fixture.nativeElement.querySelector('.sidebar') as HTMLElement).getBoundingClientRect();
  }

  function offsetsOf(fixture: ComponentFixture<SidebarHostComponent>): number[] {
    const rail = railOf(fixture);
    return itemsOf(fixture).map(item => Math.round((item.getBoundingClientRect().top - rail.top) * 100) / 100);
  }

  it('gives every item the shared row height in both modes', () => {
    for (const collapsed of [false, true]) {
      const fixture = render(collapsed);
      const items = itemsOf(fixture);

      expect(items.length).toBeGreaterThan(1);
      for (const item of items) {
        expect(item.getBoundingClientRect().height)
          .withContext(`"${item.textContent?.trim()}" collapsed: ${collapsed}`)
          .toBe(NAV_ITEM_HEIGHT);
      }

      fixture.destroy();
    }
  });

  it('gives collapsed items and dividers the same gutter as the rail', () => {
    const fixture = render(true);
    const rail = railOf(fixture);

    const boxes: HTMLElement[] = [
      ...itemsOf(fixture),
      ...Array.from<HTMLElement>(fixture.nativeElement.querySelectorAll('.sidebar-divider')),
    ];

    for (const box of boxes) {
      const rect = box.getBoundingClientRect();

      expect(rect.left - rail.left).withContext('left gutter').toBeGreaterThan(0);
      expect(rail.right - rect.right).withContext('right gutter').toBeGreaterThan(0);
    }
  });

  // The jumping this replaces (issue #443) came from the items re-laying themselves out while the
  // sidebar width was still animating. Now nothing inside an item moves at all: the icon column is
  // as wide as the collapsed rail in both modes, so the icons are already where they end up.
  it('keeps every icon on the same horizontal position when the sidebar collapses', () => {
    const centers = (fixture: ComponentFixture<SidebarHostComponent>): number[] => {
      const rail = railOf(fixture);
      return Array.from<HTMLElement>(fixture.nativeElement.querySelectorAll('.nav-icon'))
        .map(icon => {
          const rect = icon.getBoundingClientRect();
          return Math.round((rect.left + rect.width / 2 - rail.left) * 100) / 100;
        });
    };

    const expanded = centers(render(false));
    const collapsedFixture = render(true);
    const collapsed = centers(collapsedFixture);
    const rail = railOf(collapsedFixture);

    expect(collapsed).toEqual(expanded);
    for (const center of collapsed) {
      expect(Math.abs(center - rail.width / 2)).withContext('icon off the rail centre').toBeLessThan(1);
    }
  });

  it('keeps every item at the same vertical position when the sidebar collapses', () => {
    const expanded = offsetsOf(render(false));
    const collapsed = offsetsOf(render(true));

    expect(collapsed).toEqual(expanded);
  });

  it('caps the profile list at 176px and scrolls it inside instead of growing the sidebar', async () => {
    const many = Array.from({ length: 30 }, (_, index) => ({ id: `p${index}`, name: `Perfil ${index}` }));
    await (await RouterTestingHarness.create()).navigateByUrl('/deck');
    const fixture = render(false, 1200, many);
    const list = fixture.nativeElement.querySelector('.sidebar-profiles-list') as HTMLElement;

    expect(list.getBoundingClientRect().height).toBe(176);
    expect(list.scrollHeight).toBeGreaterThan(list.clientHeight);
    expect(getComputedStyle(list).overflowY).toBe('auto');
  });

  it('scrolls the navigation column in a short window instead of clipping items', () => {
    const many = Array.from({ length: 40 }, (_, index) => ({ id: `p${index}`, name: `Perfil ${index}` }));
    const fixture = render(false, 420, many);
    const main = fixture.nativeElement.querySelector('.sidebar-main') as HTMLElement;

    expect(main.scrollHeight).toBeGreaterThan(main.clientHeight);
    for (const item of itemsOf(fixture)) {
      expect(item.getBoundingClientRect().height).toBe(NAV_ITEM_HEIGHT);
    }
    expect(railOf(fixture).height).toBeLessThanOrEqual(420);
  });
});
