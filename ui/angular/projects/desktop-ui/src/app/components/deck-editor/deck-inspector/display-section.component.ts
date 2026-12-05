import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';

import { ActionButtonData, GridWidget } from '@macro-deck/runtime';
import { LocalizationKey, TranslatePipe, VariableService } from '@shared';
import { ScriptService } from '../../../services/script.service';
import { DisplayChipFieldComponent } from './display-chip-field.component';
import {
  DISPLAY_MAX_LINES,
  DisplayLineSize,
  addLine,
  readLines,
  removeLine,
  setLineSize,
  setLineText,
} from './display-lines';

type DisplayMode = NonNullable<ActionButtonData['displayMode']>;

/** The Display inspector sends only the fields that changed. */
export interface DisplayChange {
  readonly widgetId: string;
  readonly changes: Partial<ActionButtonData>;
}

type DisplaySource = 'variables' | 'script';
type ScriptInterval = 5 | 30 | 60 | 300;

interface ModeOption {
  readonly mode: DisplayMode;
  readonly key: LocalizationKey;
}

const MODES: readonly ModeOption[] = [
  { mode: 'text', key: 'macrodeck.app:Deck.Inspector.Display.ModeText' },
  { mode: 'image', key: 'macrodeck.app:Deck.Inspector.Display.ModeImage' },
  { mode: 'value', key: 'macrodeck.app:Deck.Inspector.Display.ModeValue' },
  { mode: 'progress', key: 'macrodeck.app:Deck.Inspector.Display.ModeProgress' },
];

const SOURCES: readonly { readonly source: DisplaySource; readonly key: LocalizationKey }[] = [
  { source: 'variables', key: 'macrodeck.app:Deck.Inspector.Display.SourceVariables' },
  { source: 'script', key: 'macrodeck.app:Deck.Inspector.Display.SourceScript' },
];

const INTERVALS: readonly { readonly seconds: ScriptInterval; readonly key: LocalizationKey }[] = [
  { seconds: 5, key: 'macrodeck.app:Deck.Inspector.Display.Interval5s' },
  { seconds: 30, key: 'macrodeck.app:Deck.Inspector.Display.Interval30s' },
  { seconds: 60, key: 'macrodeck.app:Deck.Inspector.Display.Interval1m' },
  { seconds: 300, key: 'macrodeck.app:Deck.Inspector.Display.Interval5m' },
];

/** A script that never set its interval runs every 30 seconds. */
const DEFAULT_INTERVAL: ScriptInterval = 30;

/**
 * The Display part of the inspector: what the display shows, its lines, and the text for when there is no
 * data. It never saves anything itself: every edit leaves as the fields that changed, and the page writes
 * them (with a rollback if the host rejects the write).
 */
@Component({
  selector: 'app-display-section',
  standalone: true,
  imports: [TranslatePipe, DisplayChipFieldComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './display-section.component.html',
  styleUrls: ['./display-section.component.scss']
})
export class DisplaySectionComponent {
  private readonly variableService = inject(VariableService);
  private readonly scriptService = inject(ScriptService);

  readonly widget = input.required<GridWidget>();
  readonly displayChange = output<DisplayChange>();

  protected readonly modes = MODES;
  protected readonly sourceOptions = SOURCES;
  protected readonly intervals = INTERVALS;
  protected readonly maxLines = DISPLAY_MAX_LINES;

  private readonly data = computed(() => this.widget().data as ActionButtonData);
  protected readonly mode = computed<DisplayMode>(() => this.data().displayMode ?? 'text');
  protected readonly lines = computed(() => readLines(this.data()));
  protected readonly canAddLine = computed(() => this.lines().length < DISPLAY_MAX_LINES);
  protected readonly displayValue = computed(() => this.data().displayValue ?? '');
  protected readonly emptyText = computed(() => this.data().emptyText ?? '');
  protected readonly source = computed<DisplaySource>(() => (this.data().displaySource === 'script' ? 'script' : 'variables'));
  protected readonly scriptId = computed(() => this.data().scriptId ?? '');
  protected readonly interval = computed<ScriptInterval>(() => this.data().scriptIntervalSeconds ?? DEFAULT_INTERVAL);
  protected readonly scripts = this.scriptService.sortedScripts;
  // In Script mode the output of the script is also a variable: {script}, stored as {{ script }}.
  protected readonly variableNames = computed(() => {
    const names = this.variableService.visibleForContext('widget', this.widget().id).map(variable => variable.name);
    return this.source() === 'script' ? [...names, 'script'] : names;
  });

  constructor() {
    if (this.scriptService.sortedScripts().length === 0) {
      void this.scriptService.loadScripts();
    }
  }

  protected idOf(part: string): string {
    return `display-${this.widget().id}-${part}`;
  }

  protected selectMode(mode: DisplayMode): void {
    if (mode !== this.mode()) {
      this.emit({ displayMode: mode });
    }
  }

  protected selectSource(source: DisplaySource): void {
    if (source !== this.source()) {
      this.emit({ displaySource: source });
    }
  }

  protected chooseScript(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    if (value !== '' && value !== this.scriptId()) {
      this.emit({ scriptId: value });
    }
  }

  protected chooseInterval(event: Event): void {
    const seconds = Number((event.target as HTMLSelectElement).value) as ScriptInterval;
    if (seconds !== this.interval()) {
      this.emit({ scriptIntervalSeconds: seconds });
    }
  }

  protected setValue(value: string): void {
    this.emit({ displayValue: value });
  }

  protected commitFile(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    if (value !== this.displayValue()) {
      this.setValue(value);
    }
  }

  protected commitEmpty(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    if (value !== this.emptyText()) {
      this.emit({ emptyText: value });
    }
  }

  protected setLine(index: number, text: string): void {
    this.emit(setLineText(this.data(), index, text));
  }

  protected setSize(index: number, size: DisplayLineSize): void {
    if (this.lines()[index]?.size !== size) {
      this.emit(setLineSize(this.data(), index, size));
    }
  }

  protected add(): void {
    const changes = addLine(this.data());
    if (changes) {
      this.emit(changes);
    }
  }

  protected remove(index: number): void {
    const changes = removeLine(this.data(), index);
    if (changes) {
      this.emit(changes);
    }
  }

  private emit(changes: Partial<ActionButtonData>): void {
    this.displayChange.emit({ widgetId: this.widget().id, changes });
  }
}
