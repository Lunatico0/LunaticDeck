import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AppStrings, Strings, type Profile, type Result } from '@macro-deck/runtime';
import { LocalizationService, ProfileService } from '@shared';

import { provideLocalizationTesting } from '../../../../../testing/localization-test-support';
import { NewProfileDialogComponent } from './new-profile-dialog.component';

// The modal waits this long before it reports a close (its exit animation).
const MODAL_CLOSE_WAIT_MS = 250;

const wait = (ms: number): Promise<void> => new Promise(resolve => setTimeout(resolve, ms));

describe('NewProfileDialogComponent', () => {
  let fixture: ComponentFixture<NewProfileDialogComponent>;
  let createProfile: jasmine.Spy<(name: string) => Promise<Result<Profile>>>;
  let closed: number;

  const text = (key: string): string => TestBed.inject(LocalizationService).translateKey(key);
  const root = (): HTMLElement => fixture.nativeElement;
  const input = (): HTMLInputElement => root().querySelector('input') as HTMLInputElement;
  const submit = (): HTMLButtonElement => root().querySelector('.new-profile-submit button') as HTMLButtonElement;
  const cancel = (): HTMLButtonElement => root().querySelector('.new-profile-cancel button') as HTMLButtonElement;
  const alert = (): HTMLElement | null => root().querySelector('[role="alert"]');

  function type(value: string): void {
    input().value = value;
    input().dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function deferred(): { promise: Promise<Result<Profile>>; resolve: (result: Result<Profile>) => void } {
    let resolve!: (result: Result<Profile>) => void;
    const promise = new Promise<Result<Profile>>(done => (resolve = done));
    return { promise, resolve };
  }

  beforeEach(async () => {
    createProfile = jasmine.createSpy('createProfile').and.resolveTo({ success: true });
    closed = 0;

    await TestBed.configureTestingModule({
      imports: [NewProfileDialogComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: ProfileService, useValue: { createProfile } },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(NewProfileDialogComponent);
    fixture.componentInstance.closed.subscribe(() => closed++);
    fixture.detectChanges();
    await fixture.whenStable();
  });

  it('shows the title, a visible label tied to the name field and both buttons', () => {
    expect(root().querySelector('.modal-title')?.textContent?.trim()).toBe(text(AppStrings.Nav.NewProfile));

    const label = root().querySelector('label') as HTMLLabelElement;
    expect(label.textContent?.trim()).toBe(text(AppStrings.Widgets.Profile.Name));
    expect(label.htmlFor).toBeTruthy();
    expect(input().id).toBe(label.htmlFor);

    expect(cancel().textContent?.trim()).toBe(text(Strings.Common.Cancel));
    expect(submit().textContent?.trim()).toBe(text(AppStrings.Nav.CreateProfile));
  });

  it('keeps Create profile disabled while the name is empty or only spaces', () => {
    expect(submit().disabled).toBeTrue();

    type('   ');
    expect(submit().disabled).toBeTrue();

    type('Stream');
    expect(submit().disabled).toBeFalse();
  });

  it('creates the profile with the trimmed name', async () => {
    type('  Stream  ');
    submit().click();
    await fixture.whenStable();

    expect(createProfile).toHaveBeenCalledOnceWith('Stream');
  });

  it('creates once even when it is submitted again while the first call is pending', async () => {
    const pending = deferred();
    createProfile.and.returnValue(pending.promise);
    type('Stream');

    submit().click();
    input().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    submit().click();
    fixture.detectChanges();

    expect(createProfile).toHaveBeenCalledTimes(1);
    expect(root().querySelector('.new-profile-submit .sb-loading')).not.toBeNull();

    pending.resolve({ success: true });
    await fixture.whenStable();
  });

  it('submits with Enter in the name field', async () => {
    type('Stream');
    input().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await fixture.whenStable();

    expect(createProfile).toHaveBeenCalledOnceWith('Stream');
  });

  it('does not submit with Enter while the name is empty', async () => {
    type('  ');
    input().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await fixture.whenStable();

    expect(createProfile).not.toHaveBeenCalled();
  });

  it('closes when the profile is created', async () => {
    type('Stream');
    submit().click();
    await fixture.whenStable();
    await wait(MODAL_CLOSE_WAIT_MS);

    expect(closed).toBe(1);
    expect(alert()).toBeNull();
  });

  it('stays open and says what happened when the creation fails', async () => {
    createProfile.and.resolveTo({ success: false, error: { code: 'VALIDATION_ERROR', message: 'A profile with that name already exists.' } });
    type('Stream');
    submit().click();
    await fixture.whenStable();
    fixture.detectChanges();
    await wait(MODAL_CLOSE_WAIT_MS);

    expect(alert()?.textContent?.trim()).toBe('A profile with that name already exists.');
    expect(closed).toBe(0);
    expect(root().querySelector('shared-modal')).not.toBeNull();
    expect(submit().disabled).toBeFalse();
  });

  it('falls back to the generic message when the failure carries none', async () => {
    createProfile.and.resolveTo({ success: false });
    type('Stream');
    submit().click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(alert()?.textContent?.trim()).toBe(text(AppStrings.Nav.NewProfileFailed));
    expect(closed).toBe(0);
  });

  it('lets a failed attempt be retried', async () => {
    createProfile.and.resolveTo({ success: false });
    type('Stream');
    submit().click();
    await fixture.whenStable();
    fixture.detectChanges();

    createProfile.and.resolveTo({ success: true });
    submit().click();
    await fixture.whenStable();
    await wait(MODAL_CLOSE_WAIT_MS);

    expect(createProfile).toHaveBeenCalledTimes(2);
    expect(closed).toBe(1);
  });

  it('closes without creating anything on Escape', async () => {
    type('Stream');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await wait(MODAL_CLOSE_WAIT_MS);

    expect(createProfile).not.toHaveBeenCalled();
    expect(closed).toBe(1);
  });

  it('closes without creating anything on Cancel', async () => {
    type('Stream');
    cancel().click();
    await wait(MODAL_CLOSE_WAIT_MS);

    expect(createProfile).not.toHaveBeenCalled();
    expect(closed).toBe(1);
  });
});
