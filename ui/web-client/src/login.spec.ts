import { readFileSync } from 'fs';
import { ClientAppStrings, ClientAppStringsDefaults } from '@macro-deck/runtime';
import { Client, type SignInResult } from './client';
import { createLoginForm } from './login';

describe('login form', () => {
  let client: Client;
  let form: HTMLFormElement;
  const refused: SignInResult = { ok: false, message: 'refused' };

  const modeToggle = () => form.querySelector('.wc-pair-mode') as HTMLButtonElement;
  const input = (name: string) => form.querySelector(`input[name="${name}"]`) as HTMLInputElement | null;
  const type = (value: string) => {
    const field = input('pairing-code') as HTMLInputElement;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  };
  const submit = () => form.dispatchEvent(new Event('submit', { cancelable: true }));
  const settle = () => new Promise(resolve => setTimeout(resolve, 0));

  beforeEach(() => {
    client = new Client(() => 'http://host', 'client-1');
    spyOn(client, 'signInWithPairingCode').and.returnValue(Promise.resolve(refused));
    spyOn(client, 'signIn').and.returnValue(Promise.resolve(refused));
    form = createLoginForm(client).element as HTMLFormElement;
    document.body.appendChild(form);
  });

  afterEach(() => form.remove());

  it('offers the pairing code as six boxes that never bring up the phone keyboard', () => {
    const field = input('pairing-code') as HTMLInputElement;

    expect(form.querySelectorAll('.wc-otp-cell').length).toBe(6);
    expect(field.getAttribute('inputmode')).toBe('none');
    expect(field.getAttribute('autocomplete')).toBe('one-time-code');
  });

  describe('own keypad', () => {
    const key = (digit: string) => Array.prototype.slice.call(form.querySelectorAll('.wc-keypad-key'))
      .filter((candidate: HTMLButtonElement) => candidate.textContent === digit)[0] as HTMLButtonElement;
    const backspace = () => form.querySelector('.wc-keypad-backspace') as HTMLButtonElement;
    const shown = () => Array.prototype.slice.call(form.querySelectorAll('.wc-otp-cell'))
      .map((cell: HTMLElement) => cell.textContent).join('');

    it('has the ten digits and a backspace key', () => {
      expect(form.querySelectorAll('.wc-keypad-key').length).toBe(10);
      for (const digit of '0123456789') expect(key(digit)).toBeDefined();
      expect(backspace().getAttribute('aria-label')).toBe(client.translate(ClientAppStrings.Auth.Backspace));
    });

    it('fills the boxes and clears the last one with backspace', () => {
      key('4').click();
      key('8').click();
      key('2').click();
      expect(shown()).toBe('482');

      backspace().click();
      expect(shown()).toBe('48');
    });

    it('signs in when the sixth digit is tapped and not before', () => {
      for (const digit of '12345') key(digit).click();
      expect(client.signInWithPairingCode).not.toHaveBeenCalled();

      key('6').click();
      expect(client.signInWithPairingCode).toHaveBeenCalledWith('123456');
    });

    it('is not shown on the password tab', () => {
      modeToggle().click();
      expect(form.querySelectorAll('.wc-keypad-key').length).toBe(0);
    });
  });

  it('has no segmented control: the way to the password is a text button under the instructions', () => {
    expect(form.querySelector('.wc-seg')).toBeNull();
    expect(form.querySelectorAll('.wc-seg-option').length).toBe(0);
    const toggle = modeToggle();
    expect(toggle.textContent).toBe('Sign in with a password');
    expect(toggle.previousElementSibling!.classList.contains('wc-pair-instructions')).toBeTrue();
  });

  it('swaps the label of the text button with the mode', () => {
    modeToggle().click();
    expect(modeToggle().textContent).toBe('Sign in with a code');
    modeToggle().click();
    expect(modeToggle().textContent).toBe('Sign in with a password');
  });

  it('does not switch mode while a sign in is running', () => {
    modeToggle().click();
    (input('username') as HTMLInputElement).value = 'owner';
    (input('password') as HTMLInputElement).value = 'secret';
    submit();
    modeToggle().click();
    expect(input('password')).not.toBeNull();
  });

  describe('the sign in button', () => {
    const submitButton = () => form.querySelector('button[type="submit"]') as HTMLButtonElement;

    // The bug: `.wc-btn { display: inline-flex }` beats the browser's `[hidden] { display: none }`,
    // so the attribute alone never hid the button. jsdom does not evaluate that cascade for
    // inline-flex, so the rule that restores `display: none` is checked in the stylesheet itself.
    const css = readFileSync('../../ui/web-client/src/styles.css', 'utf8');

    it('has the hidden attribute in code mode and not in password mode', () => {
      expect(submitButton().hidden).toBeTrue();
      modeToggle().click();
      expect(submitButton().hidden).toBeFalse();
    });

    it('is really hidden: a button rule makes the hidden attribute win over its own display', () => {
      expect(css).toMatch(/\.wc-btn\[hidden\]\s*\{[^}]*display:\s*none/);
    });
  });

  it('names the PC in the title when it is known and falls back to a generic one', () => {
    const named = createLoginForm(client, { pcName: 'PC-ESCRITORIO' }).element;
    expect(named.querySelector('.wc-login-title')!.textContent).toContain('PC-ESCRITORIO');
    expect(form.querySelector('.wc-login-title')!.textContent).toBe(client.translate(ClientAppStrings.Auth.PairTitleUnnamed));
  });

  it('shows the back button only when the Android bridge exists and uses it to switch PC', () => {
    expect(form.querySelector('.wc-login-back')).toBeNull();

    const switchHost = jasmine.createSpy('switchHost');
    (window as any).LunaticDeckNative = { switchHost };
    try {
      const bridged = createLoginForm(client).element;
      const back = bridged.querySelector('.wc-login-back') as HTMLButtonElement;
      expect(back.getAttribute('aria-label')).toBe(client.translate(ClientAppStrings.Auth.Back));
      back.click();
      expect(switchHost).toHaveBeenCalled();
    } finally {
      delete (window as any).LunaticDeckNative;
    }
  });

  it('has the instructions and the expiry note', () => {
    expect(form.textContent).toContain(client.translate(ClientAppStrings.Auth.PairInstructions));
    expect(form.textContent).toContain(client.translate(ClientAppStrings.Auth.PairExpiry));
  });

  it('switches to username and password and back to the pairing code', () => {
    modeToggle().click();
    expect(input('pairing-code')).toBeNull();
    expect(input('password')).not.toBeNull();

    modeToggle().click();
    expect(input('pairing-code')).not.toBeNull();
    expect(input('password')).toBeNull();
  });

  it('signs in as soon as the sixth digit is typed', () => {
    type('12345');
    expect(client.signInWithPairingCode).not.toHaveBeenCalled();

    type('123456');
    expect(client.signInWithPairingCode).toHaveBeenCalledWith('123456');
  });

  it('marks an incomplete code as invalid instead of sending it', () => {
    type('12345');
    submit();

    expect(client.signInWithPairingCode).not.toHaveBeenCalled();
    expect((input('pairing-code') as HTMLInputElement).getAttribute('aria-invalid')).toBe('true');
  });

  it('accepts a pasted code with a space and keeps only six digits in the boxes', () => {
    type('123 456');

    expect(client.signInWithPairingCode).toHaveBeenCalledWith('123456');
    const shown = Array.prototype.slice.call(form.querySelectorAll('.wc-otp-cell'))
      .map((cell: HTMLElement) => cell.textContent).join('');
    expect(shown).toBe('123456');
  });

  it('accepts digits from full-width, Arabic and Devanagari keyboards', async () => {
    for (const typed of ['１２３４５６', '١٢٣٤٥٦', '۱۲۳۴۵۶', '१२३४५६']) {
      type(typed);
      await settle();
    }

    expect((client.signInWithPairingCode as jasmine.Spy).calls.allArgs())
      .toEqual([['123456'], ['123456'], ['123456'], ['123456']]);
  });

  it('empties the boxes after a refused code', async () => {
    type('123456');
    await settle();

    expect((input('pairing-code') as HTMLInputElement).value).toBe('');
  });

  it('signs in with username and password after switching', () => {
    modeToggle().click();
    (input('username') as HTMLInputElement).value = ' owner ';
    (input('password') as HTMLInputElement).value = 'secret';
    submit();

    expect(client.signIn).toHaveBeenCalledWith('owner', 'secret');
  });

  describe('the strings of the Lunatic screens', () => {
    const NEW_KEYS = [
      'Auth.Back', 'Auth.Backspace', 'Auth.PairTitle', 'Auth.PairTitleUnnamed', 'Auth.PairInstructions',
      'Auth.PairExpiry', 'Auth.SignInWithPassword', 'Auth.SignInWithCode', 'WebClient.Reconnecting.BodyNamed', 'WebClient.Reconnecting.SwitchHost',
      'Deck.ScreenSaver.Hint',
    ];
    const dir = '../../host/src/MacroDeckHost.Localization/Localization/';
    const valueOf = (file: string, key: string): string | null => {
      const escaped = key.split('.').join('\\.');
      const match = new RegExp('<data name="' + escaped + '"[^>]*>\\s*<value>([^<]*)</value>')
        .exec(readFileSync(dir + file, 'utf8'));
      return match === null ? null : match[1];
    };

    it('exist in English and in Spanish, and the Spanish is not a copy', () => {
      for (const key of NEW_KEYS) {
        const english = valueOf('Strings.resx', key);
        const spanish = valueOf('Strings.es.resx', key);
        expect(english).withContext(`en ${key}`).toBeTruthy();
        expect(spanish).withContext(`es ${key}`).toBeTruthy();
        expect(spanish).withContext(`es differs ${key}`).not.toBe(english as string);
        expect(ClientAppStringsDefaults['macrodeck.app:' + key]).withContext(`generated ${key}`).toBe(english as string);
      }
    });

    it('use no exclamation mark and no dash in the Spanish', () => {
      for (const key of NEW_KEYS) {
        expect(valueOf('Strings.es.resx', key) as string).withContext(key).not.toMatch(/[!\u2013\u2014]/);
      }
    });
  });
});
