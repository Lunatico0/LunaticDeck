import {
  ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, OnInit, Output, computed, inject, signal,
} from '@angular/core';

import { WidgetType, resolveLocalizedText } from '@macro-deck/runtime';
import { LocalizationService, TranslatePipe, WidgetTypeCatalogService, type WidgetTypeInfo } from '@shared';
import { compareByDefaultOrder } from '../../widgets/widget-type-selector/widget-type-selector.component';
import { DISPLAY_PALETTE_ID } from './display-preset';

/** Where the pointer is, in viewport pixels, while an item of the palette is being dragged. */
export interface PalettePoint {
  readonly type: string;
  readonly x: number;
  readonly y: number;
}

/** Pointer travel under this many pixels is a tap, not a drag. */
export const PALETTE_DRAG_THRESHOLD_PX = 6;

// The catalogue carries no icon, so the palette maps the built-in types to the editor's icon set. A
// type from a plugin falls back to the puzzle piece.
const TYPE_ICONS: Readonly<Record<string, string>> = {
  [WidgetType.ActionButton]: 'icon-action-button-type',
  [WidgetType.MusicPlayer]: 'icon-music-player-type',
  [WidgetType.Slider]: 'icon-sliders',
  [WidgetType.Weather]: 'icon-weather-type',
  [WidgetType.HistoryGraph]: 'icon-history-graph-type',
  [WidgetType.Clock]: 'icon-clock-type',
  [WidgetType.Countdown]: 'icon-clock-type',
  [WidgetType.Stopwatch]: 'icon-clock-type',
  [WidgetType.Gauges]: 'icon-chart',
  [WidgetType.Battery]: 'icon-battery',
};
const FALLBACK_ICON = 'icon-puzzle';
// There is no screen glyph of its own in the icon set, so the Display uses the desktop one.
const DISPLAY_ICON = 'icon-device-desktop';
const DISPLAY_NAME_KEY = 'macrodeck.app:Deck.Palette.Display';

/** One button of the palette: a catalogue type, or the Display, which has no catalogue entry of its own. */
interface PaletteItem {
  readonly id: string;
  readonly type: WidgetTypeInfo | null;
}

interface Press {
  readonly type: string;
  readonly startX: number;
  readonly startY: number;
}

/**
 * The "Add to the grid" palette: the widget types the host offers, as buttons. A tap (or Enter) asks to
 * add the type; pressing and moving past a small threshold drags it instead. The drag runs on pointer
 * events, not on HTML5 drag and drop, because the shell swallows native drops. The palette only
 * reports the pointer; the page owns the grid and decides whether the type fits.
 */
@Component({
  selector: 'app-deck-palette',
  standalone: true,
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './deck-palette.component.html',
  styleUrls: ['./deck-palette.component.scss']
})
export class DeckPaletteComponent implements OnInit {
  private readonly catalog = inject(WidgetTypeCatalogService);
  private readonly localization = inject(LocalizationService);

  @Output() typeAdd = new EventEmitter<string>();
  @Output() dragMove = new EventEmitter<PalettePoint>();
  @Output() dragDrop = new EventEmitter<PalettePoint>();
  @Output() dragCancel = new EventEmitter<void>();

  // The Display sits right after the Action Button it is built on, and only exists while that type does.
  protected readonly items = computed<PaletteItem[]>(() => {
    const items: PaletteItem[] = [];
    for (const type of [...this.catalog.types()].sort(compareByDefaultOrder)) {
      items.push({ id: type.id, type });
      if (type.id === WidgetType.ActionButton) {
        items.push({ id: DISPLAY_PALETTE_ID, type: null });
      }
    }
    return items;
  });

  protected readonly ghost = signal<{ item: PaletteItem; x: number; y: number } | null>(null);

  private press: Press | null = null;
  private suppressClick = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.stopListening());
  }

  ngOnInit(): void {
    void this.catalog.load();
  }

  protected name(item: PaletteItem): string {
    if (!item.type) {
      return this.localization.translateKey(DISPLAY_NAME_KEY);
    }
    return resolveLocalizedText(item.type.name, this.localization) || item.id;
  }

  protected iconClass(item: PaletteItem): string {
    return item.type ? (TYPE_ICONS[item.id] ?? FALLBACK_ICON) : DISPLAY_ICON;
  }

  protected onClick(typeId: string): void {
    if (this.suppressClick) {
      return;
    }
    this.typeAdd.emit(typeId);
  }

  protected onPointerDown(typeId: string, event: PointerEvent): void {
    if (event.button !== 0 || !event.isPrimary) {
      return;
    }
    this.stopListening();
    this.press = { type: typeId, startX: event.clientX, startY: event.clientY };
    document.addEventListener('pointermove', this.onPointerMove);
    document.addEventListener('pointerup', this.onPointerUp);
    document.addEventListener('pointercancel', this.onPointerCancel);
    document.addEventListener('keydown', this.onKeyDown, true);
  }

  private readonly onPointerMove = (event: PointerEvent): void => {
    const press = this.press;
    if (!press) {
      return;
    }

    if (!this.ghost()) {
      const travelled = Math.hypot(event.clientX - press.startX, event.clientY - press.startY);
      if (travelled < PALETTE_DRAG_THRESHOLD_PX) {
        return;
      }
    }

    const item = this.items().find(i => i.id === press.type);
    if (item) {
      this.ghost.set({ item, x: event.clientX, y: event.clientY });
    }
    this.dragMove.emit({ type: press.type, x: event.clientX, y: event.clientY });
  };

  private readonly onPointerUp = (event: PointerEvent): void => {
    const press = this.press;
    const wasDragging = this.ghost() !== null;
    this.finish(wasDragging);
    if (press && wasDragging) {
      this.dragDrop.emit({ type: press.type, x: event.clientX, y: event.clientY });
    }
  };

  private readonly onPointerCancel = (): void => {
    if (this.finish(this.ghost() !== null)) {
      this.dragCancel.emit();
    }
  };

  private readonly onKeyDown = (event: KeyboardEvent): void => {
    if (event.key !== 'Escape' || !this.ghost()) {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    this.finish(true);
    this.dragCancel.emit();
  };

  // Ends the gesture. Returns whether a drag was under way. A drag must not also count as a tap: the
  // click the browser sends after a release on the same button is swallowed for this one turn only,
  // because a release elsewhere sends no click and would leave the flag stuck.
  private finish(wasDragging: boolean): boolean {
    this.stopListening();
    this.press = null;
    this.ghost.set(null);
    if (wasDragging) {
      this.suppressClick = true;
      setTimeout(() => { this.suppressClick = false; }, 0);
    }
    return wasDragging;
  }

  private stopListening(): void {
    document.removeEventListener('pointermove', this.onPointerMove);
    document.removeEventListener('pointerup', this.onPointerUp);
    document.removeEventListener('pointercancel', this.onPointerCancel);
    document.removeEventListener('keydown', this.onKeyDown, true);
  }
}
