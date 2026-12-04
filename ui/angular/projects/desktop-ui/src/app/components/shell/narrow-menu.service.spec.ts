import { Component, provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { NARROW_MENU_QUERY, NarrowMenuService } from './narrow-menu.service';

@Component({ standalone: true, template: '' })
class BlankPageComponent {}

/** A MediaQueryList whose match can be flipped from the test, like a window being resized. */
class FakeMediaQueryList {
  private readonly listeners = new Set<(event: MediaQueryListEvent) => void>();
  constructor(public matches: boolean) {}

  addEventListener(_type: string, listener: (event: MediaQueryListEvent) => void): void {
    this.listeners.add(listener);
  }

  removeEventListener(_type: string, listener: (event: MediaQueryListEvent) => void): void {
    this.listeners.delete(listener);
  }

  get listenerCount(): number {
    return this.listeners.size;
  }

  resizeTo(matches: boolean): void {
    this.matches = matches;
    this.listeners.forEach(listener => listener({ matches } as MediaQueryListEvent));
  }
}

describe('NarrowMenuService', () => {
  let query: FakeMediaQueryList;
  let matchMediaSpy: jasmine.Spy;

  function create(narrow: boolean): NarrowMenuService {
    query = new FakeMediaQueryList(narrow);
    matchMediaSpy = spyOn(window, 'matchMedia').and.returnValue(query as unknown as MediaQueryList);
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          { path: 'deck', component: BlankPageComponent },
          { path: 'devices', component: BlankPageComponent },
        ]),
      ],
    });
    return TestBed.inject(NarrowMenuService);
  }

  it('asks the one named query for the narrow window, below 1000 px', () => {
    create(false);

    expect(NARROW_MENU_QUERY).toBe('(max-width: 999.98px)');
    expect(matchMediaSpy).toHaveBeenCalledOnceWith(NARROW_MENU_QUERY);
  });

  it('starts narrow or not as the window is, and closed', () => {
    const service = create(true);

    expect(service.isNarrow()).toBeTrue();
    expect(service.isOpen()).toBeFalse();
  });

  it('starts not narrow when the window is wide', () => {
    expect(create(false).isNarrow()).toBeFalse();
  });

  it('follows the window when it crosses the breakpoint', () => {
    const service = create(false);

    query.resizeTo(true);
    expect(service.isNarrow()).toBeTrue();

    query.resizeTo(false);
    expect(service.isNarrow()).toBeFalse();
  });

  it('opens and closes the menu while narrow', () => {
    const service = create(true);

    service.open();
    expect(service.isOpen()).toBeTrue();

    service.close();
    expect(service.isOpen()).toBeFalse();
  });

  it('does not open the menu at normal width, where the sidebar is already on screen', () => {
    const service = create(false);

    service.open();

    expect(service.isOpen()).toBeFalse();
  });

  it('closes the menu when the window goes back to normal width', () => {
    const service = create(true);
    service.open();

    query.resizeTo(false);

    expect(service.isOpen()).toBeFalse();
  });

  it('closes the menu when the route changes', async () => {
    const service = create(true);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/deck');
    service.open();

    await router.navigateByUrl('/devices');

    expect(service.isOpen()).toBeFalse();
  });

  it('stops listening to the window when the service is destroyed', () => {
    create(true);
    expect(query.listenerCount).toBe(1);

    TestBed.resetTestingModule();

    expect(query.listenerCount).toBe(0);
  });
});
