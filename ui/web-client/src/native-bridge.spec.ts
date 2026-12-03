import { NATIVE_SETTINGS_EVENT, getNativeBridge, nativeSwitchHost, onNativeSettingsChanged } from './native-bridge';

describe('native bridge', () => {
  const install = (bridge: unknown) => { (window as any).LunaticDeckNative = bridge; };

  afterEach(() => { delete (window as any).LunaticDeckNative; });

  describe('without the Android shell', () => {
    it('finds no bridge and nothing to switch to', () => {
      expect(getNativeBridge()).toBeNull();
      expect(nativeSwitchHost()).toBeNull();
    });

    it('still lets a listener subscribe and unsubscribe quietly', () => {
      const listener = jasmine.createSpy('listener');
      const off = onNativeSettingsChanged(listener);
      window.dispatchEvent(new Event(NATIVE_SETTINGS_EVENT));
      off();
      window.dispatchEvent(new Event(NATIVE_SETTINGS_EVENT));
      expect(listener).toHaveBeenCalledTimes(1);
    });
  });

  describe('with the Android shell', () => {
    it('calls the native methods with their arguments', () => {
      const bridge = {
        vibrate: jasmine.createSpy('vibrate'),
        setDimmed: jasmine.createSpy('setDimmed'),
        openSettings: jasmine.createSpy('openSettings'),
        switchHost: jasmine.createSpy('switchHost'),
      };
      install(bridge);

      const native = getNativeBridge()!;
      native.vibrate(12);
      native.setDimmed(true);
      native.openSettings();
      nativeSwitchHost()!();

      expect(bridge.vibrate).toHaveBeenCalledWith(12);
      expect(bridge.setDimmed).toHaveBeenCalledWith(true);
      expect(bridge.openSettings).toHaveBeenCalled();
      expect(bridge.switchHost).toHaveBeenCalled();
    });

    it('reads the values the app owns', () => {
      install({
        appVersion: () => '1.2.3',
        pcName: () => 'PC-ESCRITORIO',
        language: () => 'es',
        dimAfterSeconds: () => 45,
        screensaverEnabled: () => true,
      });

      const native = getNativeBridge()!;
      expect(native.appVersion()).toBe('1.2.3');
      expect(native.pcName()).toBe('PC-ESCRITORIO');
      expect(native.language()).toBe('es');
      expect(native.dimAfterSeconds()).toBe(45);
      expect(native.screensaverEnabled()).toBeTrue();
    });

    it('reads an empty PC name as no name and anything but es or en as no language', () => {
      install({ pcName: () => '', language: () => 'de' });
      expect(getNativeBridge()!.pcName()).toBeNull();
      expect(getNativeBridge()!.language()).toBeNull();
    });

    it('answers with neutral values for a method the shell does not have', () => {
      install({});

      const native = getNativeBridge()!;
      expect(() => { native.vibrate(12); native.setDimmed(true); native.openSettings(); }).not.toThrow();
      expect(native.appVersion()).toBe('');
      expect(native.pcName()).toBeNull();
      expect(native.language()).toBeNull();
      expect(native.dimAfterSeconds()).toBeNull();
      expect(native.screensaverEnabled()).toBeNull();
      expect(nativeSwitchHost()).toBeNull();
    });

    it('swallows a native method that throws', () => {
      const boom = () => { throw new Error('native failure'); };
      install({
        vibrate: boom, setDimmed: boom, openSettings: boom, switchHost: boom,
        appVersion: boom, pcName: boom, language: boom, dimAfterSeconds: boom, screensaverEnabled: boom,
      });

      const native = getNativeBridge()!;
      expect(() => { native.vibrate(12); native.setDimmed(false); native.openSettings(); nativeSwitchHost()!(); })
        .not.toThrow();
      expect(native.appVersion()).toBe('');
      expect(native.pcName()).toBeNull();
      expect(native.language()).toBeNull();
      expect(native.dimAfterSeconds()).toBeNull();
      expect(native.screensaverEnabled()).toBeNull();
    });

    it('reads a bad number as no value', () => {
      install({ dimAfterSeconds: () => 'soon', screensaverEnabled: () => 'yes' });
      expect(getNativeBridge()!.dimAfterSeconds()).toBeNull();
      expect(getNativeBridge()!.screensaverEnabled()).toBeNull();
    });

    it('tells a listener when the user changes a native setting, until it unsubscribes', () => {
      install({});
      const listener = jasmine.createSpy('listener');

      const off = onNativeSettingsChanged(listener);
      window.dispatchEvent(new Event('lunaticdeck-native-settings'));
      expect(listener).toHaveBeenCalledTimes(1);

      off();
      window.dispatchEvent(new Event('lunaticdeck-native-settings'));
      expect(listener).toHaveBeenCalledTimes(1);
    });
  });
});
