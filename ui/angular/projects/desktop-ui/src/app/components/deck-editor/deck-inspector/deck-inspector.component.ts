import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, EventEmitter, Input, OnChanges, OnInit, Output, SimpleChanges, computed, inject, signal } from '@angular/core';

import { ActionButtonData, AppStrings, GridRect, GridWidget, WidgetIconRef, WidgetType, canPlaceGroup, iconPackRef, iconPackReferenceOf, readWidgetIconRef, resolveLocalizedText } from '@macro-deck/runtime';
import { IconImageService, LocalizationService, TranslatePipe, WidgetTypeCatalogService } from '@shared';
import { IconPackService } from '../../../services/icon-pack.service';
import { IconPickerDialogComponent } from '../../icon-picker-dialog/icon-picker-dialog.component';
import { DeckPaletteComponent, PalettePoint } from '../deck-palette/deck-palette.component';
import { DisplayChange, DisplaySectionComponent } from './display-section.component';

/** One row of the "Icons by state" section: a state, or the single Normal row over the base icon. */
interface IconRow {
  /** The state this row edits; null for the single Normal row, which edits the base icon. */
  readonly stateId: string | null;
  readonly key: string;
  readonly name: string;
  readonly subtitle: string;
  readonly url: string | null;
}

/** The row whose Change button opened the picker. */
interface PickerTarget {
  readonly widgetId: string;
  readonly stateId: string | null;
  readonly targetName: string;
  readonly stateName: string;
}

/**
 * The right column of the Deck page. With nothing selected it holds the palette and the grid size.
 * With one widget selected it shows the basics of that widget (type, size, delete) and a button to the
 * full editor; an action button also gets its action summary, label and icon, and a Display (an action button with
 * the `display` preset) gets the Display sections instead. With several it only counts them. The page owns the grid and the folder, so everything
 * comes in as inputs and leaves as outputs.
 */
@Component({
  selector: 'app-deck-inspector',
  standalone: true,
  imports: [NgTemplateOutlet, TranslatePipe, DeckPaletteComponent, IconPickerDialogComponent, DisplaySectionComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './deck-inspector.component.html',
  styleUrls: ['./deck-inspector.component.scss']
})
export class DeckInspectorComponent implements OnInit, OnChanges {
  private readonly catalog = inject(WidgetTypeCatalogService);
  private readonly localization = inject(LocalizationService);
  private readonly iconPacks = inject(IconPackService);
  private readonly iconImage = inject(IconImageService);

  @Input() cols = 5;
  @Input() rows = 3;
  @Input() minCols = 1;
  @Input() maxCols = 16;
  @Input() minRows = 1;
  @Input() maxRows = 16;
  @Input() colsLocked = false;
  @Input() rowsLocked = false;
  @Input() lockNote = '';
  @Input() selectionCount = 0;
  /** The widget of a one-item selection; null for no selection or for several. */
  @Input() selectedWidget: GridWidget | null = null;
  /** Every widget of the folder, so a size change can be checked against the neighbours. */
  @Input() widgets: readonly GridWidget[] = [];
  /** Largest span a device allows, or null for no limit. */
  @Input() maxWidgetCols: number | null = null;
  @Input() maxWidgetRows: number | null = null;

  @Output() colsChange = new EventEmitter<number>();
  @Output() rowsChange = new EventEmitter<number>();
  @Output() typeAdd = new EventEmitter<string>();
  @Output() dragMove = new EventEmitter<PalettePoint>();
  @Output() dragDrop = new EventEmitter<PalettePoint>();
  @Output() dragCancel = new EventEmitter<void>();
  @Output() layoutCommit = new EventEmitter<ReadonlyMap<string, GridRect>>();
  @Output() widgetEdit = new EventEmitter<GridWidget>();
  @Output() widgetDelete = new EventEmitter<string>();
  @Output() selectionDelete = new EventEmitter<void>();
  /** The label was confirmed (Enter or leaving the field) with a value that differs from the saved one. */
  @Output() labelChange = new EventEmitter<{ widgetId: string; label: string }>();
  /** An icon was picked (or removed, undefined) and differs from the saved one. */
  @Output() iconChange = new EventEmitter<{ widgetId: string; icon: WidgetIconRef | undefined }>();
  /** An icon was picked (or removed, undefined) for one state and differs from the saved one. */
  @Output() stateIconChange = new EventEmitter<{ widgetId: string; stateId: string; icon: WidgetIconRef | undefined }>();
  /** The Display sections changed some fields of the widget. */
  @Output() displayChange = new EventEmitter<DisplayChange>();

  /** True after a size change that overlapped a neighbour or left the grid; it was not saved. */
  protected readonly doesNotFit = signal(false);

  /** Set while the icon picker is open for a row. */
  protected readonly pickerTarget = signal<PickerTarget | null>(null);

  /** The label last sent up, so the blur that follows an Enter does not send it twice. */
  private lastSentLabel: { widgetId: string; label: string } | null = null;

  // Icon id to name, built once per change of the packs or their icons and not once per row per render.
  private readonly iconNames = computed(() => {
    const names = new Map<string, string>();
    for (const pack of this.iconPacks.packs()) {
      for (const icon of this.iconPacks.iconsFor(pack.id)()) {
        if (!names.has(icon.id)) {
          names.set(icon.id, icon.name);
        }
      }
    }
    return names;
  });

  ngOnInit(): void {
    // The icon names of the rows come from the packs; the dialog loads them too, but the rows show before it opens.
    if (this.iconPacks.packs().length === 0) {
      void this.iconPacks.loadPacks();
    }
  }

  ngOnChanges(changes: SimpleChanges): void {
    const change = changes['selectedWidget'];
    // A save hands back the same widget as a new object: only a different widget resets the transient state.
    if (change && (change.firstChange || change.previousValue?.id !== change.currentValue?.id)) {
      this.doesNotFit.set(false);
      this.pickerTarget.set(null);
      this.lastSentLabel = null;
    }
  }

  protected typeName(widget: GridWidget): string {
    const info = this.catalog.types().find(t => t.id === widget.type);
    return (info ? resolveLocalizedText(info.name, this.localization) : '') || widget.type;
  }

  protected isActionButton(widget: GridWidget): boolean {
    return widget.type === WidgetType.ActionButton;
  }

  protected isDisplay(widget: GridWidget): boolean {
    return this.isActionButton(widget) && this.buttonData(widget).preset === 'display';
  }

  private buttonData(widget: GridWidget): ActionButtonData {
    return widget.data as ActionButtonData;
  }

  // Read only: the name of the first block of the flows. Changing the action stays in the full editor, because
  // the host reacts to a new flow (it adopts states and icons from the provider) and a direct write would skip that.
  protected actionSummary(widget: GridWidget): string {
    const block = (this.buttonData(widget).flows ?? []).flatMap(flow => flow.children ?? [])[0];
    return block ? (block.label || block.actionId || block.blockType) : '';
  }

  protected labelOf(widget: GridWidget): string {
    const label = this.buttonData(widget).label;
    return typeof label === 'string' ? label : '';
  }

  // The host editor locks the field while a provider owns the icon.

  // An icon provider decides the icon.
  protected iconLocked(widget: GridWidget): boolean {
    return !!this.buttonData(widget).iconProvider;
  }

  protected iconOf(widget: GridWidget): WidgetIconRef | undefined {
    const data = this.buttonData(widget);
    return readWidgetIconRef(data.icon, data.iconId);
  }

  // One row per state; without states (or in state mode with none yet) a single Normal row over the base icon.
  protected iconRows(widget: GridWidget): IconRow[] {
    const data = this.buttonData(widget);
    const states = data.stateMode === true ? (data.states ?? []) : [];
    if (states.length === 0) {
      return [this.iconRow(null, 'base', this.normalName(), this.iconOf(widget))];
    }
    return states.map((state, index) => this.iconRow(
      state.id,
      state.id,
      state.label?.trim() || (index === 0 ? this.normalName() : this.localization.translateKey(
        AppStrings.Deck.Inspector.Icons.StateNumbered, { number: index + 1 })),
      readWidgetIconRef(state.appearance?.icon, state.appearance?.iconId),
      index > 0,
    ));
  }

  private normalName(): string {
    return this.localization.translateKey(AppStrings.Deck.Inspector.Icons.StateNormal);
  }

  // A state after the first that has no icon of its own shows the icon of Normal, so its subtitle says so.
  private iconRow(stateId: string | null, key: string, name: string, icon: WidgetIconRef | undefined, inheritsNormal = false): IconRow {
    const reference = iconPackReferenceOf(icon);
    return {
      stateId,
      key,
      name,
      subtitle: !icon
        ? this.localization.translateKey(inheritsNormal ? AppStrings.Deck.Inspector.Icons.SameAsNormal : AppStrings.Deck.Inspector.Icons.None)
        : this.iconName(reference) || this.localization.translateKey(AppStrings.Deck.Inspector.Icons.Unnamed),
      url: this.iconImage.getIconUrl(reference, 128),
    };
  }

  // IconPackService has no lookup by id, so the name comes from the map built over the packs already listed.
  private iconName(iconId: string | undefined): string {
    return iconId ? this.iconNames().get(iconId) ?? '' : '';
  }

  // Missing or null means on, the same default the host uses.
  protected tintOn(widget: GridWidget): boolean {
    return this.buttonData(widget).tintSvgIcons !== false;
  }

  // Saved through the page's display handler, which writes the field and rolls back if the host rejects it.
  protected toggleTint(widget: GridWidget): void {
    this.displayChange.emit({ widgetId: widget.id, changes: { tintSvgIcons: !this.tintOn(widget) } });
  }

  protected openPicker(widget: GridWidget, row: IconRow): void {
    if (this.iconLocked(widget)) {
      return;
    }
    this.pickerTarget.set({
      widgetId: widget.id,
      stateId: row.stateId,
      targetName: this.labelOf(widget) || this.typeName(widget),
      stateName: row.name,
    });
  }

  protected closePicker(): void {
    this.pickerTarget.set(null);
  }

  protected onIconPicked(iconId: string): void {
    const target = this.pickerTarget();
    this.pickerTarget.set(null);
    const widget = target ? this.widgets.find(w => w.id === target.widgetId) ?? this.selectedWidget : null;
    if (!target || !widget || widget.id !== target.widgetId) {
      return;
    }
    const icon = iconPackRef(iconId);
    if (target.stateId === null) {
      this.pickIcon(widget, icon);
      return;
    }
    const state = (this.buttonData(widget).states ?? []).find(s => s.id === target.stateId);
    const current = readWidgetIconRef(state?.appearance?.icon, state?.appearance?.iconId);
    if (current?.type !== icon.type || current.reference !== icon.reference) {
      this.stateIconChange.emit({ widgetId: widget.id, stateId: target.stateId, icon });
    }
  }

  protected commitLabel(widget: GridWidget, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    const last = this.lastSentLabel;
    if (value === this.labelOf(widget) || (last?.widgetId === widget.id && last.label === value)) {
      return;
    }
    this.lastSentLabel = { widgetId: widget.id, label: value };
    this.labelChange.emit({ widgetId: widget.id, label: value });
  }

  // Any edit after a send makes the same value worth sending again, e.g. when the first save was refused.
  protected labelEdited(): void {
    this.lastSentLabel = null;
  }

  protected pickIcon(widget: GridWidget, icon: WidgetIconRef | undefined): void {
    const current = this.iconOf(widget);
    const unchanged = icon
      ? current?.type === icon.type && current.reference === icon.reference
      : current === undefined;
    if (!unchanged) {
      this.iconChange.emit({ widgetId: widget.id, icon });
    }
  }

  // Less stops at 1. More stops at the grid edge and at the span a device allows. A neighbour is not
  // a reason to disable it: the tap must be possible so the note can say why it did not apply.
  protected sizeDisabled(widget: GridWidget, axis: 'w' | 'h', delta: 1 | -1): boolean {
    if (widget.isPinned) {
      return true;
    }
    const isW = axis === 'w';
    const span = isW ? widget.w : widget.h;
    if (delta < 0) {
      return span <= 1;
    }
    const edge = isW ? widget.x + widget.w >= this.cols : widget.y + widget.h >= this.rows;
    const limit = isW ? this.maxWidgetCols : this.maxWidgetRows;
    return edge || (limit !== null && span >= limit);
  }

  protected resizeBy(widget: GridWidget, axis: 'w' | 'h', delta: 1 | -1): void {
    if (this.sizeDisabled(widget, axis, delta)) {
      return;
    }
    const rect: GridRect = {
      x: widget.x,
      y: widget.y,
      w: widget.w + (axis === 'w' ? delta : 0),
      h: widget.h + (axis === 'h' ? delta : 0),
    };
    const others = this.widgets
      .filter(other => other.id !== widget.id)
      .map(other => ({ x: other.x, y: other.y, w: other.w, h: other.h }));
    if (!canPlaceGroup([rect], this.cols, this.rows, others)) {
      this.doesNotFit.set(true);
      return;
    }
    this.doesNotFit.set(false);
    this.layoutCommit.emit(new Map([[widget.id, rect]]));
  }

  protected step(axis: 'cols' | 'rows', delta: number): void {
    const isCols = axis === 'cols';
    const current = isCols ? this.cols : this.rows;
    const min = isCols ? this.minCols : this.minRows;
    const max = isCols ? this.maxCols : this.maxRows;
    const next = Math.min(max, Math.max(min, current + delta));
    if (next === current) {
      return;
    }
    (isCols ? this.colsChange : this.rowsChange).emit(next);
  }
}
