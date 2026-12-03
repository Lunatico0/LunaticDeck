import { ClientAppStrings } from '@macro-deck/runtime';
import { createAppRail, type AppRailHandle } from './app-rail';

describe('app rail', () => {
  let root: HTMLElement;
  let opened: number;
  let labels: Record<string, string>;
  let rail: AppRailHandle;

  beforeEach(() => {
    root = document.createElement('div');
    document.body.appendChild(root);
    opened = 0;
    labels = {};
    rail = createAppRail({
      root,
      translate: key => labels[key] ?? key,
      openSettings: () => { opened++; },
    });
  });

  afterEach(() => root.remove());

  const gear = () => rail.element.querySelector('button') as HTMLButtonElement;

  it('is a landmark inside the root, labelled with the sidebar string', () => {
    expect(rail.element.parentNode).toBe(root);
    expect(rail.element.tagName).toBe('ASIDE');
    expect(rail.element.getAttribute('aria-label')).toBe(ClientAppStrings.WebClient.Settings.Sidebar);
  });

  it('holds only the settings gear, labelled with the open-settings string', () => {
    expect(rail.element.querySelectorAll('button').length).toBe(1);
    expect(gear().getAttribute('aria-label')).toBe(ClientAppStrings.WebClient.Settings.OpenSettings);
    expect(gear().querySelector('svg')).not.toBeNull();
  });

  it('opens the settings when the gear is pressed', () => {
    gear().click();

    expect(opened).toBe(1);
  });

  it('starts out of the way, and tells the root to make room only while shown', () => {
    expect(rail.isShown()).toBeFalse();
    expect(rail.element.hasAttribute('hidden')).toBeTrue();
    expect(root.classList.contains('wc-root-railed')).toBeFalse();

    rail.setShown(true);
    expect(rail.isShown()).toBeTrue();
    expect(rail.element.hasAttribute('hidden')).toBeFalse();
    expect(root.classList.contains('wc-root-railed')).toBeTrue();

    rail.setShown(false);
    expect(rail.element.hasAttribute('hidden')).toBeTrue();
    expect(root.classList.contains('wc-root-railed')).toBeFalse();
  });

  it('relabels itself on repaint', () => {
    labels[ClientAppStrings.WebClient.Settings.Sidebar] = 'Barra';
    labels[ClientAppStrings.WebClient.Settings.OpenSettings] = 'Abrir ajustes';

    rail.repaint();

    expect(rail.element.getAttribute('aria-label')).toBe('Barra');
    expect(gear().getAttribute('aria-label')).toBe('Abrir ajustes');
  });
});
