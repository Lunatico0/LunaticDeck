import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';

/**
 * The one place that says what a narrow window is: under 1000 px the sidebar gives way to a top bar
 * and a menu panel. 999.98px, not 999px, so a fractional width just under 1000 does not fall in a gap.
 */
export const NARROW_MENU_QUERY = '(max-width: 999.98px)';

/** Whether the window is narrow, and whether the menu panel of a narrow window is open. */
@Injectable({ providedIn: 'root' })
export class NarrowMenuService {
  private readonly query = window.matchMedia(NARROW_MENU_QUERY);

  readonly isNarrow = signal(this.query.matches);
  readonly isOpen = signal(false);

  constructor() {
    const onChange = (event: MediaQueryListEvent): void => {
      this.isNarrow.set(event.matches);
      if (!event.matches) this.close();
    };
    this.query.addEventListener('change', onChange);

    const navigation = inject(Router).events.subscribe(event => {
      if (event instanceof NavigationEnd) this.close();
    });

    inject(DestroyRef).onDestroy(() => {
      this.query.removeEventListener('change', onChange);
      navigation.unsubscribe();
    });
  }

  open(): void {
    if (this.isNarrow()) this.isOpen.set(true);
  }

  close(): void {
    this.isOpen.set(false);
  }
}
