import { Component, EventEmitter, Input, Output, ChangeDetectionStrategy } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';

import { RouterLink, RouterLinkActive } from '@angular/router';
import { TooltipDirective } from '../../../overlay/tooltip/tooltip.directive';
import { SidebarNavItem } from '../../../../services';

@Component({
  selector: 'app-nav-item',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, NgTemplateOutlet, TooltipDirective],
  templateUrl: './nav-item.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./nav-item.component.scss']
})
export class NavItemComponent {
  @Input({ required: true }) item!: SidebarNavItem;
  @Input() isCollapsed = false;
  @Input() active = false;

  @Output() action = new EventEmitter<string>();

  /** Name of the item for the collapsed tooltip: its own tooltip text when it has one, else the label. */
  protected get name(): string {
    return this.item.tooltip ?? this.item.label;
  }

  /** State of the item in words (what waits, why it is off, its badge), as the tooltip's second line. */
  protected get secondary(): string | null {
    return this.item.indicatorLabel ?? this.item.reason ?? this.item.badge ?? null;
  }

  /** Accessible name while collapsed, since the label is not on screen then. */
  protected get collapsedName(): string {
    return this.secondary ? `${this.name} · ${this.secondary}` : this.name;
  }
}
