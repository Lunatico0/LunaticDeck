// The single typed door to the Android shell. The shell injects `window.LunaticDeckNative`; in a browser
// there is none and every caller must behave as it always did. Each native call is wrapped, so a shell
// that lacks a method or throws never breaks the page.

export const NATIVE_SETTINGS_EVENT = 'lunaticdeck-native-settings';

export type NativeLanguage = 'es' | 'en';

export interface NativeBridge {
  vibrate(ms: number): void;
  setDimmed(dimmed: boolean): void;
  openSettings(): void;
  appVersion(): string;
  // Null when the app does not know the PC.
  pcName(): string | null;
  // Null when the shell does not say, or says a language the product does not ship.
  language(): NativeLanguage | null;
  // Seconds of inactivity before dimming, 0 for never. Null when the shell does not say.
  dimAfterSeconds(): number | null;
  screensaverEnabled(): boolean | null;
}

type RawBridge = { [method: string]: unknown };

function rawBridge(): RawBridge | null {
  const bridge = (window as unknown as { LunaticDeckNative?: RawBridge | null }).LunaticDeckNative;
  return bridge === undefined || bridge === null ? null : bridge;
}

function hasMethod(bridge: RawBridge, name: string): boolean {
  return typeof bridge[name] === 'function';
}

// Called as a method of the bridge, never detached: the Android JavaScript interface needs its receiver.
function call(bridge: RawBridge, name: string, args: unknown[]): { ok: boolean; value: unknown } {
  if (!hasMethod(bridge, name)) return { ok: false, value: undefined };
  try {
    return { ok: true, value: (bridge[name] as (...a: unknown[]) => unknown).apply(bridge, args) };
  } catch (_error) {
    return { ok: false, value: undefined };
  }
}

export function getNativeBridge(): NativeBridge | null {
  const bridge = rawBridge();
  if (bridge === null) return null;

  return {
    vibrate: ms => { call(bridge, 'vibrate', [ms]); },
    setDimmed: dimmed => { call(bridge, 'setDimmed', [dimmed]); },
    openSettings: () => { call(bridge, 'openSettings', []); },
    appVersion: () => {
      const result = call(bridge, 'appVersion', []);
      return result.ok && typeof result.value === 'string' ? result.value : '';
    },
    pcName: () => {
      const result = call(bridge, 'pcName', []);
      return result.ok && typeof result.value === 'string' && result.value !== '' ? result.value : null;
    },
    language: () => {
      const result = call(bridge, 'language', []);
      return result.value === 'es' || result.value === 'en' ? result.value : null;
    },
    dimAfterSeconds: () => {
      const result = call(bridge, 'dimAfterSeconds', []);
      return result.ok && typeof result.value === 'number' && isFinite(result.value) ? result.value : null;
    },
    screensaverEnabled: () => {
      const result = call(bridge, 'screensaverEnabled', []);
      return result.ok && typeof result.value === 'boolean' ? result.value : null;
    },
  };
}

// Only a shell that can switch PC offers the way back to the list of PCs.
export function nativeSwitchHost(): (() => void) | null {
  const bridge = rawBridge();
  if (bridge === null || !hasMethod(bridge, 'switchHost')) return null;
  return () => { call(bridge, 'switchHost', []); };
}

// Fired when the user changes a native setting in the app's own settings.
export function onNativeSettingsChanged(listener: () => void): () => void {
  const handler = () => listener();
  window.addEventListener(NATIVE_SETTINGS_EVENT, handler);
  return () => window.removeEventListener(NATIVE_SETTINGS_EVENT, handler);
}
