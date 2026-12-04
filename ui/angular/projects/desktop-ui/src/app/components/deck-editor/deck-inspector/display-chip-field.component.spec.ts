import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { DisplayChipFieldComponent } from './display-chip-field.component';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

describe('DisplayChipFieldComponent', () => {
  let fixture: ComponentFixture<DisplayChipFieldComponent>;
  let saved: string[];

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [DisplayChipFieldComponent],
      providers: [provideZonelessChangeDetection(), ...provideLocalizationTesting()],
    });
    fixture = TestBed.createComponent(DisplayChipFieldComponent);
    saved = [];
    fixture.componentInstance.valueChange.subscribe(v => saved.push(v));
    fixture.componentRef.setInput('label', 'Value');
    fixture.componentRef.setInput('variables', ['spotify_volume', 'spotify_artist', 'cpu']);
    fixture.componentRef.setInput('value', '');
    fixture.detectChanges();
  });

  const host = (): HTMLElement => fixture.nativeElement;
  const input = (): HTMLInputElement => host().querySelector('input')!;
  const options = (): string[] =>
    Array.from(host().querySelectorAll('[role="option"]')).map(o => o.textContent!.trim());

  function type(text: string): void {
    const field = input();
    field.value = text;
    field.setSelectionRange(text.length, text.length);
    field.dispatchEvent(new Event('input', { bubbles: true }));
    fixture.detectChanges();
  }

  function press(key: string): void {
    input().dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  }

  function blur(): void {
    input().dispatchEvent(new Event('blur'));
    fixture.detectChanges();
  }

  it('shows what the host stored as {name} and draws the chips under the field', () => {
    fixture.componentRef.setInput('value', 'Ahora {{ vars.spotify_artist }}');
    fixture.detectChanges();

    expect(input().value).toBe('Ahora {spotify_artist}');
    expect(Array.from(host().querySelectorAll('.chip')).map(c => c.textContent!.trim())).toEqual(['{spotify_artist}']);
  });

  it('typing an open brace opens the variable list with every variable', () => {
    type('{');

    expect(input().getAttribute('aria-expanded')).toBe('true');
    expect(options()).toEqual(['spotify_volume', 'spotify_artist', 'cpu']);
  });

  it('keeps filtering as you type after the brace and shows no list once the brace is closed', () => {
    type('{spo');
    expect(options()).toEqual(['spotify_volume', 'spotify_artist']);

    type('{spotify_volume}');
    expect(host().querySelector('[role="listbox"]')).toBeNull();
  });

  it('Enter picks the highlighted variable, and the arrows move the highlight', () => {
    type('hola {spo');
    press('ArrowDown');
    press('Enter');

    expect(input().value).toBe('hola {spotify_artist}');
    expect(host().querySelector('[role="listbox"]')).toBeNull();
    expect(saved).toEqual([]);
  });

  it('Escape closes the list and leaves the text as it was', () => {
    type('{sp');
    press('Escape');

    expect(host().querySelector('[role="listbox"]')).toBeNull();
    expect(input().value).toBe('{sp');
  });

  it('clicking a variable of the list picks it', () => {
    type('{cp');
    host().querySelector<HTMLElement>('[role="option"]')!.dispatchEvent(
      new MouseEvent('mousedown', { bubbles: true, cancelable: true }));
    host().querySelector<HTMLElement>('[role="option"]')!.click();
    fixture.detectChanges();

    expect(input().value).toBe('{cpu}');
  });

  it('saves the chips as {{ vars.name }} when you leave the field', () => {
    type('Vol {spotify_volume}%');
    blur();

    expect(saved).toEqual(['Vol {{ vars.spotify_volume }}%']);
  });

  it('Enter with no list open saves too', () => {
    type('{cpu}');
    press('Enter');

    expect(saved).toEqual(['{{ vars.cpu }}']);
  });

  it('saves nothing when the text did not change', () => {
    fixture.componentRef.setInput('value', '{{ vars.cpu }}');
    fixture.detectChanges();

    blur();

    expect(saved).toEqual([]);
  });

  it('puts the typed text back when a new value arrives from the host', () => {
    type('draft');
    fixture.componentRef.setInput('value', 'from host');
    fixture.detectChanges();

    expect(input().value).toBe('from host');
  });

  it('names the field with its label for assistive tech', () => {
    expect(input().getAttribute('aria-label')).toBe('Value');
  });
});
