import { Component, provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { ModalComponent } from '@shared';
import { MenuPanelComponent } from './menu-panel.component';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

@Component({
  standalone: true,
  imports: [MenuPanelComponent],
  template: `
    <app-menu-panel (closed)="closedCount = closedCount + 1">
      <button id="first" type="button">First</button>
      <a id="link" href="/deck">Link</a>
      <button id="last" type="button">Last</button>
    </app-menu-panel>`,
})
class HostComponent {
  closedCount = 0;
}

describe('MenuPanelComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const el = (selector: string): HTMLElement | null =>
    fixture.debugElement.query(By.css(selector))?.nativeElement ?? null;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [provideZonelessChangeDetection(), ...provideLocalizationTesting()],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    document.body.appendChild(fixture.nativeElement);
    host = fixture.componentInstance;
    fixture.detectChanges();
    await fixture.whenStable();
  });

  afterEach(() => fixture.nativeElement.remove());

  it('is a modal dialog named Sections', () => {
    const dialog = el('.menu-panel')!;

    expect(dialog.getAttribute('role')).toBe('dialog');
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(dialog.getAttribute('aria-label')).toBe('Sections');
  });

  it('is the 280 px menu panel, from the token, with a scrim behind it', () => {
    expect(getComputedStyle(el('.menu-panel')!).width).toBe('280px');
    expect(el('.menu-scrim')).not.toBeNull();
  });

  it('shows what it is given', () => {
    expect(el('.menu-panel #first')).not.toBeNull();
  });

  it('closes on Escape', () => {
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(host.closedCount).toBe(1);
  });

  it('leaves Escape to an open modal on top of it', () => {
    spyOn(ModalComponent, 'openCount').and.returnValue(1);

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(host.closedCount).toBe(0);
  });

  it('closes when the scrim is tapped, and not when the panel is', () => {
    el('.menu-panel')!.click();
    expect(host.closedCount).toBe(0);

    el('.menu-scrim')!.click();
    expect(host.closedCount).toBe(1);
  });

  it('closes when a link inside is followed, even to the page already open', () => {
    const link = el('#link')!;
    link.addEventListener('click', event => event.preventDefault());

    link.click();

    expect(host.closedCount).toBe(1);
  });

  it('does not close for a plain button inside', () => {
    el('#first')!.click();

    expect(host.closedCount).toBe(0);
  });

  it('puts the focus on its first element when it opens', () => {
    expect(document.activeElement).toBe(el('#first'));
  });

  it('traps the focus: the CDK anchors around the panel send it from one end to the other', async () => {
    const anchors = Array.from(
      fixture.nativeElement.querySelectorAll('.cdk-visually-hidden[tabindex="0"]')) as HTMLElement[];
    expect(anchors.length).toBe(2);

    anchors[1].dispatchEvent(new FocusEvent('focus'));
    expect(document.activeElement).toBe(el('#first'));

    anchors[0].dispatchEvent(new FocusEvent('focus'));
    expect(document.activeElement).toBe(el('#last'));
  });
});
