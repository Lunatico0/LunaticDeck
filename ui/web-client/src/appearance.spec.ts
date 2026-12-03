import {
  setCustomPropertySupportForTesting,
  type SystemFontFace,
  UiFont,
  type UiFontBackend,
} from '@macro-deck/runtime';
import { Appearance } from './appearance';
import { RenderingModeStore, SIMPLE_RENDERING_CLASS } from './rendering-mode';

describe('appearance', () => {
  let matchMediaStub: (query: string) => MediaQueryList;
  let prefersDark: boolean;

  beforeEach(() => {
    window.localStorage.clear();
    document.documentElement.className = '';
    prefersDark = true;
    matchMediaStub = () => ({
      matches: prefersDark,
      addEventListener: () => undefined,
      addListener: () => undefined,
    }) as unknown as MediaQueryList;
    (window as unknown as { matchMedia: unknown }).matchMedia = matchMediaStub;
  });

  it('is always dark, whatever the device prefers and whatever an older version saved', () => {
    prefersDark = false;
    document.documentElement.className = 'light';
    window.localStorage.setItem('md.appearance.themeMode', 'light');
    window.localStorage.setItem('macro-deck.theme-mode', 'light');

    const appearance = new Appearance();
    appearance.applyFromHost('light', '#ff0000');

    expect(appearance.resolvedTheme()).toBe('dark');
    expect(document.documentElement.classList.contains('dark')).toBeTrue();
    expect(document.documentElement.classList.contains('light')).toBeFalse();
  });

  it('never sets a user accent, so the stylesheet teal stays', () => {
    window.localStorage.setItem('md.appearance.accentColor', '#00ff00');
    window.localStorage.setItem('macro-deck.accent-color', '#804020');

    const appearance = new Appearance();
    appearance.applyFromHost('dark', '#ff0000');

    const style = document.documentElement.style;
    expect(style.getPropertyValue('--color-accent')).toBe('');
    expect(style.getPropertyValue('--color-accent-hover')).toBe('');
    expect(style.getPropertyValue('--color-accent-muted')).toBe('');
  });

  describe('global font', () => {
    const inter: SystemFontFace = {
      faceId: 'inter-400', family: 'Inter', weight: 400, width: 5, slant: 'upright', styleName: 'Regular',
      remoteRenderable: true,
    };
    const added: unknown[] = [];
    const backend: UiFontBackend = {
      create: (family, source) => ({ family, source }),
      add: face => added.push(face),
      remove: face => added.splice(added.indexOf(face), 1),
      onLoadingDone: () => undefined,
    };

    beforeEach(() => {
      added.length = 0;
      setCustomPropertySupportForTesting(true);
    });

    afterEach(() => {
      setCustomPropertySupportForTesting(null);
      document.documentElement.style.removeProperty('--font-sans');
    });

    const withFont = () => {
      const appearance = new Appearance();
      appearance.useUiFont(new UiFont(document.documentElement, backend), () => Promise.resolve([inter]),
        faceId => `http://host/api/system/fonts/${faceId}/file`);
      return appearance;
    };
    const fontSans = () => document.documentElement.style.getPropertyValue('--font-sans');

    it('uses the host font and downloads its faces from the host', async () => {
      const appearance = withFont();

      appearance.applyFromHost('dark', '#ff0000', 'Inter');
      await Promise.resolve();

      expect(fontSans()).toContain('"Inter"');
      expect(added).toEqual([{ family: 'MacroDeckUiFont', source: 'url(http://host/api/system/fonts/inter-400/file)' }]);
    });

    it('returns to the system font when the host clears it', () => {
      const appearance = withFont();
      appearance.applyFromHost('dark', '#ff0000', 'Inter');

      appearance.applyFromHost('dark', '#ff0000', '');

      expect(fontSans()).toBe('');
    });

    it('keeps the font when a host that does not know the setting answers', () => {
      const appearance = withFont();
      appearance.applyFromHost('dark', '#ff0000', 'Inter');

      appearance.applyFromHost('light', '#ff0000', undefined);

      expect(appearance.fontFamily()).toBe('Inter');
      expect(fontSans()).toContain('"Inter"');
    });

    it('paints the first frame in the font this device last showed', () => {
      withFont().applyFromHost('dark', '#ff0000', 'Inter');
      document.documentElement.style.removeProperty('--font-sans');

      withFont();

      expect(fontSans()).toContain('"Inter"');
    });
  });
});

describe('rendering mode', () => {
  beforeEach(() => {
    window.localStorage.clear();
    document.documentElement.className = '';
  });

  it('marks the document so one rule can simplify every widget at once', () => {
    const store = new RenderingModeStore();
    expect(document.documentElement.classList.contains(SIMPLE_RENDERING_CLASS)).toBeFalse();

    store.set('simple');
    expect(store.simple()).toBeTrue();
    expect(document.documentElement.classList.contains(SIMPLE_RENDERING_CLASS)).toBeTrue();

    store.set('standard');
    expect(document.documentElement.classList.contains(SIMPLE_RENDERING_CLASS)).toBeFalse();
  });

  it('remembers the choice on this device, because it is the device that is slow', () => {
    new RenderingModeStore().set('simple');

    document.documentElement.className = '';
    expect(new RenderingModeStore().simple()).toBeTrue();
  });

  it('tells its listeners, so a deck already on screen is repainted', () => {
    const store = new RenderingModeStore();
    let changes = 0;
    store.onChange(() => { changes++; });

    store.set('simple');
    expect(changes).toBe(1);

    // Setting the mode it is already in is not a change and must not repaint the deck.
    store.set('simple');
    expect(changes).toBe(1);
  });
});
