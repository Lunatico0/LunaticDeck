import { type SystemFontFace, type ThemeMode, type UiFont } from '@macro-deck/runtime';

/** The web client has one theme: Lunatic Console, dark, with the fixed teal accent. */
export type ResolvedTheme = 'dark';

const STORAGE_KEY_FONT = 'md.appearance.fontFamily';

export class Appearance {
  private font = '';
  private readonly listeners: Array<() => void> = [];
  private uiFont: UiFont | null = null;
  private fontFaces: readonly SystemFontFace[] | null = null;
  private loadFontFaces: (() => Promise<readonly SystemFontFace[]>) | null = null;
  private fontFileUrl: (faceId: string) => string = faceId => faceId;

  constructor() {
    this.restoreFromCache();
    this.applyToDom();
  }

  useUiFont(
    uiFont: UiFont,
    loadFaces: () => Promise<readonly SystemFontFace[]>,
    fileUrl: (faceId: string) => string,
  ): void {
    this.uiFont = uiFont;
    this.loadFontFaces = loadFaces;
    this.fontFileUrl = fileUrl;
    this.applyFont();
  }

  fontFamily(): string {
    return this.font;
  }

  /** Always dark: neither the device preference nor the host's theme setting changes it. */
  resolvedTheme(): ResolvedTheme {
    return 'dark';
  }

  onChange(listener: () => void): () => void {
    this.listeners.push(listener);
    return () => {
      const at = this.listeners.indexOf(listener);
      if (at >= 0) this.listeners.splice(at, 1);
    };
  }

  /**
   * The host still reports a theme mode and an accent, because the PC editor has both. The phone
   * ignores them; only the font the host chose is taken.
   */
  applyFromHost(_mode: ThemeMode | undefined, _accent: string | undefined, fontFamily?: string): void {
    if (fontFamily !== undefined) this.font = fontFamily;
    this.cache();
    this.applyToDom();
  }

  private applyFont(): void {
    const uiFont = this.uiFont;
    if (uiFont === null) return;

    const load = this.loadFontFaces;
    if (this.font && this.fontFaces === null && load !== null) {
      this.loadFontFaces = null;
      load().then(
        faces => {
          this.fontFaces = faces;
          this.applyFont();
        },
        () => {
          this.loadFontFaces = load;
        });
    }
    uiFont.apply(this.font, this.fontFaces ?? [], this.fontFileUrl);
  }

  private cache(): void {
    try {
      window.localStorage.setItem(STORAGE_KEY_FONT, this.font);
    } catch {
      // Storage refused; the font still applies, it is just re-fetched on the next load.
    }
  }

  private restoreFromCache(): void {
    // Only the font is read back. A theme mode or an accent saved by an older version is left
    // where it is and never looked at.
    try {
      this.font = window.localStorage.getItem(STORAGE_KEY_FONT) ?? '';
    } catch {
      // No cache; the first paint uses the defaults and the host corrects it.
    }
  }

  private applyToDom(): void {
    const root = document.documentElement;
    // Dark is the only theme, so a stale `light` class is cleared rather than trusted. The accent is
    // the stylesheet's teal: no inline --color-accent is written, which would beat it.
    root.classList.remove('light');
    root.classList.add('dark');
    this.applyFont();

    for (let index = 0; index < this.listeners.length; index++) this.listeners[index]();
  }
}
