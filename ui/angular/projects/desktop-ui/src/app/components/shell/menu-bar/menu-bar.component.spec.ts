import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';

import { SidebarNavItem } from '../../../services';
import { NarrowMenuService } from '../narrow-menu.service';
import { MenuBarComponent } from './menu-bar.component';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

const notifications: SidebarNavItem = {
  id: 'notifications',
  label: 'Notifications',
  icon: 'bell',
  action: 'open-notifications',
  indicator: '3',
  indicatorLabel: '3 new',
  tone: 'neutral',
};

describe('MenuBarComponent', () => {
  let fixture: ComponentFixture<MenuBarComponent>;
  let menu: NarrowMenuService;

  const openButton = (): HTMLButtonElement =>
    fixture.debugElement.query(By.css('.menu-bar-open')).nativeElement;

  beforeEach(async () => {
    spyOn(window, 'matchMedia').and.returnValue({
      matches: true, addEventListener: () => {}, removeEventListener: () => {},
    } as unknown as MediaQueryList);

    await TestBed.configureTestingModule({
      imports: [MenuBarComponent],
      providers: [provideZonelessChangeDetection(), provideRouter([]), ...provideLocalizationTesting()],
    }).compileComponents();

    menu = TestBed.inject(NarrowMenuService);
    fixture = TestBed.createComponent(MenuBarComponent);
    document.body.appendChild(fixture.nativeElement);
    fixture.componentRef.setInput('section', 'Deck');
    fixture.componentRef.setInput('notifications', notifications);
    fixture.detectChanges();
  });

  afterEach(() => fixture.nativeElement.remove());

  it('is a 56 px bar', () => {
    expect(getComputedStyle(fixture.debugElement.query(By.css('.menu-bar')).nativeElement).height).toBe('56px');
  });

  it('has an Open menu button that says whether the menu is open', () => {
    expect(openButton().getAttribute('aria-label')).toBe('Open menu');
    expect(openButton().getAttribute('aria-expanded')).toBe('false');

    menu.open();
    fixture.detectChanges();

    expect(openButton().getAttribute('aria-expanded')).toBe('true');
  });

  it('opens the menu from that button', () => {
    openButton().click();

    expect(menu.isOpen()).toBeTrue();
  });

  it('shows the logo and the active section', () => {
    expect(fixture.debugElement.query(By.css('.menu-bar-logo'))).not.toBeNull();
    expect(fixture.debugElement.query(By.css('.menu-bar-section')).nativeElement.textContent.trim()).toBe('Deck');
  });

  it('shows Notifications with its badge, as the same nav item the sidebar uses', () => {
    const item = fixture.debugElement.query(By.css('app-nav-item'));

    expect(item).not.toBeNull();
    expect(item.nativeElement.textContent).toContain('3');
    expect((item.nativeElement as HTMLElement).querySelector('button')?.getAttribute('aria-label'))
      .toBe('Notifications · 3 new');
  });

  it('reports the Notifications action', () => {
    const actions: string[] = [];
    fixture.componentInstance.itemAction.subscribe(action => actions.push(action));

    (fixture.debugElement.query(By.css('app-nav-item button')).nativeElement as HTMLButtonElement).click();

    expect(actions).toEqual(['open-notifications']);
  });

  it('draws no Notifications when there is no such item', () => {
    fixture.componentRef.setInput('notifications', null);
    fixture.detectChanges();

    expect(fixture.debugElement.query(By.css('app-nav-item'))).toBeNull();
  });

  it('gives the focus back to Open menu when the menu closes', () => {
    menu.open();
    fixture.detectChanges();
    (document.activeElement as HTMLElement | null)?.blur();

    menu.close();
    fixture.detectChanges();

    expect(document.activeElement).toBe(openButton());
  });

  it('does not take the focus on first draw, when the menu was never open', () => {
    expect(document.activeElement).not.toBe(openButton());
  });
});
