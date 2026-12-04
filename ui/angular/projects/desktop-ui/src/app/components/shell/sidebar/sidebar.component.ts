import { Component, ElementRef, EventEmitter, Input, Output, ChangeDetectionStrategy, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { AppStrings } from '@macro-deck/runtime';
import { LocalizationService } from '@shared';
import { filter, map } from 'rxjs';

import {
  SIDEBAR_COLLAPSED_WIDTH,
  SIDEBAR_EXPANDED_WIDTH,
  SidebarNavGroup,
  SidebarNavItem,
} from '../../../services';
import { TooltipDirective } from '../../overlay/tooltip/tooltip.directive';
import { NavItemComponent } from './nav-item/nav-item.component';
import { NewProfileDialogComponent } from './new-profile-dialog/new-profile-dialog.component';

/** A profile as the sidebar lists it: just what a row needs to draw and to report back. */
export interface SidebarProfile {
  id: string;
  name: string;
}

const COLLAPSE_ACTION = 'toggle-collapse';
const CLOSE_ACTION = 'close-menu';

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [NavItemComponent, NewProfileDialogComponent, TooltipDirective],
  templateUrl: './sidebar.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./sidebar.component.scss']
})
export class SidebarComponent {
  private readonly localization = inject(LocalizationService);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly expandedWidth = SIDEBAR_EXPANDED_WIDTH;
  protected readonly collapsedWidth = SIDEBAR_COLLAPSED_WIDTH;
  protected readonly collapsedWidthCss = `${SIDEBAR_COLLAPSED_WIDTH}px`;

  @Input() isCollapsed = false;
  /** Drawn as the narrow window's menu panel: full width, always expanded, and it ends in Close menu. */
  @Input() panel = false;
  @Input() mainItemGroups: SidebarNavGroup[] = [];
  @Input() bottomItems: SidebarNavItem[] = [];
  @Input() activeAction: string | null = null;

  @Input() profiles: SidebarProfile[] = [];
  @Input() selectedProfileId: string | null = null;

  @Output() itemAction = new EventEmitter<string>();
  @Output() profileSelected = new EventEmitter<string>();
  @Output() toggleCollapse = new EventEmitter<void>();
  @Output() closeMenu = new EventEmitter<void>();

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(event => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /** The profile tree is the Deck entry's own sub-list, so it shows only while Deck is the page. */
  protected readonly deckActive = computed(() => {
    this.url();
    return this.router.isActive('/deck', {
      paths: 'subset', queryParams: 'ignored', fragment: 'ignored', matrixParams: 'ignored',
    });
  });

  protected get profilesLabel(): string {
    return this.localization.translateKey(AppStrings.Nav.Profiles);
  }

  protected readonly newProfileOpen = signal(false);

  /** Name of the icon button beside the Profiles heading, for its accessible name and tooltip. */
  protected get newProfileLabel(): string {
    return this.localization.translateKey(AppStrings.Nav.NewProfile);
  }

  protected openNewProfile(): void {
    this.newProfileOpen.set(true);
  }

  /** The dialog is gone either way, so the focus goes back to the button that opened it. */
  protected closeNewProfile(): void {
    this.host.nativeElement.querySelector<HTMLElement>('.sidebar-new-profile')?.focus();
    this.newProfileOpen.set(false);
  }

  // The menu button is an item of the footer like the others. It is rebuilt only when what it
  // shows changes, so the input binding sees the same object on every change detection pass.
  private collapseItemCache: { collapsed: boolean; item: SidebarNavItem } | null = null;

  protected get collapseItem(): SidebarNavItem {
    const collapsed = this.isCollapsed;
    const label = this.localization.translateKey(collapsed ? AppStrings.Nav.ExpandMenu : AppStrings.Nav.CollapseMenu);
    const cached = this.collapseItemCache;
    if (cached && cached.collapsed === collapsed && cached.item.label === label) {
      return cached.item;
    }
    const item: SidebarNavItem = {
      id: 'collapse', label, icon: collapsed ? 'chevron-right' : 'chevron-left', action: COLLAPSE_ACTION,
    };
    this.collapseItemCache = { collapsed, item };
    return item;
  }

  // Close menu, the panel's own footer item. Same caching reason as the menu button above.
  private closeItemCache: SidebarNavItem | null = null;

  protected get closeItem(): SidebarNavItem {
    const label = this.localization.translateKey(AppStrings.Nav.CloseMenu);
    if (this.closeItemCache?.label !== label) {
      this.closeItemCache = { id: 'close-menu', label, icon: 'x', action: CLOSE_ACTION };
    }
    return this.closeItemCache;
  }
}
