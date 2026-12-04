import {
  ChangeDetectionStrategy, Component, ElementRef, EventEmitter, Input, Output, effect, inject,
} from '@angular/core';
import { AppStrings } from '@macro-deck/runtime';
import { LocalizationService } from '@shared';

import { SidebarNavItem } from '../../../services';
import { NarrowMenuService } from '../narrow-menu.service';
import { NavItemComponent } from '../sidebar/nav-item/nav-item.component';

/** The top bar of a narrow window: Open menu, the logo, the active section and Notifications. */
@Component({
  selector: 'app-menu-bar',
  standalone: true,
  imports: [NavItemComponent],
  templateUrl: './menu-bar.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./menu-bar.component.scss'],
})
export class MenuBarComponent {
  private readonly localization = inject(LocalizationService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly menu = inject(NarrowMenuService);

  /** Label of the nav item that is the page now, or empty when the page is none of them. */
  @Input() section = '';
  /** The Notifications item, the same one the sidebar shows, so its badge and action are shared. */
  @Input() notifications: SidebarNavItem | null = null;

  @Output() itemAction = new EventEmitter<string>();

  protected get openLabel(): string {
    return this.localization.translateKey(AppStrings.Nav.OpenMenu);
  }

  constructor() {
    // The menu was open and now it is not: the focus goes back to the button that opened it.
    let wasOpen = false;
    effect(() => {
      const open = this.menu.isOpen();
      if (wasOpen && !open) {
        this.host.nativeElement.querySelector<HTMLElement>('.menu-bar-open')?.focus();
      }
      wasOpen = open;
    });
  }
}
