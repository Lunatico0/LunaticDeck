import { ClientAppStrings } from '@macro-deck/runtime';
import { Client, SignInResult } from './client';
import { nativeSwitchHost } from './native-bridge';
import { createButton, createErrorBanner, createInput, createOtpInput } from './ui';

type LoginMode = 'code' | 'password';

const PAIRING_CODE_HINT_ID = 'wc-login-code-hint';
const PAIRING_CODE_LENGTH = 6;
const SVG_NS = 'http://www.w3.org/2000/svg';

// Chevron and backspace glyphs of the Lunatic Console captures (24 unit grid, stroked).
export const BACK_CHEVRON_PATH = 'M15 6l-6 6 6 6';
const BACKSPACE_PATH = 'M9 6h11v12H9l-6-6zM12 10l4 4M16 10l-4 4';

// Full-width, Arabic-Indic, Extended Arabic-Indic and Devanagari digits, mapped by hand because
// String#normalize is missing on the legacy targets and would not cover the last three anyway.
const DIGIT_ZEROS = [0xff10, 0x0660, 0x06f0, 0x0966];

function normalizePairingCode(raw: string): string {
  let result = '';
  for (let i = 0; i < raw.length; i++) {
    const ch = raw.charAt(i);
    if (/\s/.test(ch)) continue;
    const point = raw.charCodeAt(i);
    let mapped = ch;
    for (let z = 0; z < DIGIT_ZEROS.length; z++) {
      if (point >= DIGIT_ZEROS[z] && point <= DIGIT_ZEROS[z] + 9) mapped = String(point - DIGIT_ZEROS[z]);
    }
    result += mapped;
  }
  return result;
}

export interface LoginOptions {
  // The name of the PC being paired with, when the shell knows it.
  pcName?: string | null;
}

export function iconSvg(path: string): SVGElement {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('fill', 'none');
  svg.setAttribute('stroke', 'currentColor');
  svg.setAttribute('stroke-width', '1.75');
  svg.setAttribute('stroke-linecap', 'round');
  svg.setAttribute('stroke-linejoin', 'round');
  svg.setAttribute('aria-hidden', 'true');
  const shape = document.createElementNS(SVG_NS, 'path');
  shape.setAttribute('d', path);
  svg.appendChild(shape);
  return svg;
}

export function createLoginForm(client: Client, options: LoginOptions = {}): { element: HTMLElement } {
  const t = (key: string, args?: Record<string, unknown>) => client.translate(key, args);
  const pcName = options.pcName === undefined || options.pcName === null || options.pcName === ''
    ? null : options.pcName;

  const form = document.createElement('form');
  form.className = 'wc-login';

  // Left column: the way back, what this screen is for and how long the code lives.
  const info = document.createElement('div');
  info.className = 'wc-pair-info';
  form.appendChild(info);

  const switchHost = nativeSwitchHost();
  if (switchHost !== null) {
    const back = document.createElement('button');
    back.type = 'button';
    back.className = 'wc-round-back wc-login-back';
    back.setAttribute('aria-label', t(ClientAppStrings.Auth.Back));
    back.appendChild(iconSvg(BACK_CHEVRON_PATH));
    back.onclick = () => switchHost();
    info.appendChild(back);
  }

  const title = document.createElement('h1');
  title.className = 'wc-login-title';
  const pairTitle = pcName === null
    ? t(ClientAppStrings.Auth.PairTitleUnnamed)
    : t(ClientAppStrings.Auth.PairTitle, { pc: pcName });
  title.textContent = pairTitle;
  info.appendChild(title);

  const instructions = document.createElement('p');
  instructions.className = 'wc-pair-instructions';
  instructions.id = PAIRING_CODE_HINT_ID;
  instructions.textContent = t(ClientAppStrings.Auth.PairInstructions);
  info.appendChild(instructions);

  // The way to the other sign in: a text button under the instructions, not a control of its own.
  const modeToggle = document.createElement('button');
  modeToggle.type = 'button';
  modeToggle.className = 'wc-pair-mode';
  modeToggle.onclick = () => {
    if (submitting) return;
    setMode(mode === 'code' ? 'password' : 'code', true);
  };
  info.appendChild(modeToggle);

  const expiry = document.createElement('p');
  expiry.className = 'wc-pair-expiry';
  expiry.textContent = t(ClientAppStrings.Auth.PairExpiry);
  info.appendChild(expiry);

  // Right column: the entry itself.
  const entry = document.createElement('div');
  entry.className = 'wc-pair-entry';
  form.appendChild(entry);

  const errorSlot = document.createElement('div');
  entry.appendChild(errorSlot);

  const fields = document.createElement('div');
  fields.className = 'wc-login-fields';
  entry.appendChild(fields);

  const code = createOtpInput({
    length: PAIRING_CODE_LENGTH,
    ariaLabel: t(ClientAppStrings.Auth.PairingCode),
    name: 'pairing-code',
    describedBy: PAIRING_CODE_HINT_ID,
    autofocus: true,
    normalize: normalizePairingCode,
    onComplete: () => submitCode(),
  });
  // The boxes are filled from the keypad below: the phone keyboard must never open over the deck.
  const codeInput = code.element.querySelector('input');
  if (codeInput !== null) codeInput.setAttribute('inputmode', 'none');

  const keypadButtons: HTMLButtonElement[] = [];
  const keypadButton = (
    className: string, label: string | null, ariaLabel: string | null, icon: SVGElement | null, action: () => void,
  ): HTMLButtonElement => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'wc-keypad-btn ' + className;
    if (label !== null) button.textContent = label;
    if (ariaLabel !== null) button.setAttribute('aria-label', ariaLabel);
    if (icon !== null) button.appendChild(icon);
    // Keeps focus on the boxes, so the active one stays lit while the keypad is used.
    button.onmousedown = event => event.preventDefault();
    button.onclick = action;
    keypadButtons.push(button);
    return button;
  };

  const pressDigit = (digit: string): void => {
    if (submitting) return;
    const current = code.value();
    if (current.length >= PAIRING_CODE_LENGTH) return;
    code.setValue(current + digit);
    code.setInvalid(false);
    code.focus();
    if (code.value().length === PAIRING_CODE_LENGTH) submitCode();
  };

  const pressBackspace = (): void => {
    if (submitting) return;
    code.setValue(code.value().slice(0, -1));
    code.setInvalid(false);
    code.focus();
  };

  const keypad = document.createElement('div');
  keypad.className = 'wc-keypad';
  const layout = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '', '0', 'back'];
  for (let index = 0; index < layout.length; index++) {
    const key = layout[index];
    if (key === '') {
      keypad.appendChild(document.createElement('div'));
    } else if (key === 'back') {
      keypad.appendChild(keypadButton('wc-keypad-backspace', null, t(ClientAppStrings.Auth.Backspace),
        iconSvg(BACKSPACE_PATH), pressBackspace));
    } else {
      keypad.appendChild(keypadButton('wc-keypad-key', key, null, null, () => pressDigit(key)));
    }
  }

  const codeFields = [code.element, keypad];

  const username = createInput({
    ariaLabel: t(ClientAppStrings.Auth.Username),
    placeholder: t(ClientAppStrings.Auth.Username),
    name: 'username',
  });
  const password = createInput({
    type: 'password',
    ariaLabel: t(ClientAppStrings.Auth.Password),
    placeholder: t(ClientAppStrings.Auth.Password),
    name: 'password',
  });
  const passwordFields = [
    labelled(t(ClientAppStrings.Auth.Username), username.element),
    labelled(t(ClientAppStrings.Auth.Password), password.element),
  ];

  const submit = createButton({
    label: t(ClientAppStrings.Auth.SignIn),
    variant: 'primary',
    type: 'submit',
  });
  entry.appendChild(submit.element);

  const forgotHint = document.createElement('p');
  forgotHint.className = 'wc-login-hint';
  forgotHint.textContent = t(ClientAppStrings.Auth.ForgotPasswordHint);

  let mode: LoginMode = 'code';
  let submitting = false;

  function setMode(next: LoginMode, focus: boolean): void {
    mode = next;
    const pairing = next === 'code';
    title.textContent = pairing ? pairTitle : t(ClientAppStrings.Auth.SignIn);
    instructions.hidden = !pairing;
    modeToggle.textContent = pairing ? t(ClientAppStrings.Auth.SignInWithPassword) : t(ClientAppStrings.Auth.SignInWithCode);
    expiry.hidden = !pairing;
    // The sixth digit signs in on its own, so the pairing screen has no submit button.
    submit.element.hidden = pairing;
    fields.textContent = '';
    const shown = pairing ? codeFields : passwordFields;
    for (let index = 0; index < shown.length; index++) fields.appendChild(shown[index]);
    if (next === 'password') entry.appendChild(forgotHint);
    else if (forgotHint.parentNode === entry) entry.removeChild(forgotHint);
    errorSlot.textContent = '';
    if (focus) (pairing ? code : username).focus();
  }

  setMode('code', false);

  const setSubmitting = (value: boolean): void => {
    submitting = value;
    submit.setLoading(value);
    code.setDisabled(value);
    for (let index = 0; index < keypadButtons.length; index++) keypadButtons[index].disabled = value;
    username.setDisabled(value);
    password.setDisabled(value);
  };

  const showError = (message: string): void => {
    errorSlot.textContent = '';
    errorSlot.appendChild(createErrorBanner({
      message,
      dismissLabel: t(ClientAppStrings.Feedback.Dismiss),
    }).element);
  };

  const run = (attempt: Promise<SignInResult>, onRefused: () => void): void => {
    errorSlot.textContent = '';
    setSubmitting(true);
    void attempt.then(
      result => {
        setSubmitting(false);
        if (result.ok) return;
        onRefused();
        showError(result.message || t(ClientAppStrings.Auth.SignInFailed));
      },
      () => {
        setSubmitting(false);
        showError(t(ClientAppStrings.Auth.SignInFailed));
      });
  };

  function submitCode(): void {
    if (submitting) return;
    const value = code.value();
    // Never sent: the host would still count it against this device's sign-in attempts.
    if (value.length !== PAIRING_CODE_LENGTH) {
      code.setInvalid(true);
      code.focus();
      return;
    }
    run(client.signInWithPairingCode(value), () => {
      code.setValue('');
      code.focus();
    });
  }

  form.onsubmit = event => {
    event.preventDefault();
    if (submitting) return;

    if (mode === 'code') {
      submitCode();
      return;
    }

    const name = username.value().replace(/^\s+|\s+$/g, '');
    if (name.length === 0 || password.value().length === 0) return;

    // The password field is cleared and the name kept: a typo is nearly always in the password,
    // and retyping the name for it is the kind of thing that makes a wall-mounted tablet hated.
    run(client.signIn(name, password.value()), () => password.setValue(''));
  };

  return { element: form };
}

function labelled(text: string, control: HTMLElement): HTMLElement {
  const label = document.createElement('label');
  label.className = 'wc-login-field';

  const caption = document.createElement('span');
  caption.className = 'wc-login-label';
  caption.textContent = text;
  label.appendChild(caption);
  label.appendChild(control);

  return label;
}
