import { ChangeDetectionStrategy, Component, ElementRef, EventEmitter, Input, OnChanges, Output, SimpleChanges, ViewChild, computed, signal } from '@angular/core';

import { TranslatePipe } from '@shared';
import {
  VariableQuery,
  applyVariableChoice,
  editorToStored,
  findVariableQuery,
  splitSegments,
  storedToEditor,
} from './display-chips';

let nextFieldId = 0;

/**
 * A one line text field for the Display. It shows variables as {name} (the host stores them as
 * {{ vars.name }}) and draws them as chips under the field. Typing an open brace opens a list of the
 * host variables: it filters as you type, Enter or a click picks one, Escape closes it. The value is
 * written when you press Enter (with no list open) or leave the field, and only if it changed.
 */
@Component({
  selector: 'app-display-chip-field',
  standalone: true,
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './display-chip-field.component.html',
  styleUrls: ['./display-chip-field.component.scss']
})
export class DisplayChipFieldComponent implements OnChanges {
  /** What the host stores, with {{ vars.name }}. */
  @Input() value = '';
  /** Names of the variables the picker offers. */
  @Input() variables: readonly string[] = [];
  /** The accessible name of the field. */
  @Input() label = '';
  @Input() inputId = '';
  @Input() placeholder = '';

  @Output() valueChange = new EventEmitter<string>();

  @ViewChild('field') private field?: ElementRef<HTMLInputElement>;

  private readonly uid = `display-chip-field-${nextFieldId++}`;
  protected readonly listId = `${this.uid}-list`;

  protected readonly text = signal('');
  protected readonly query = signal<VariableQuery | null>(null);
  protected readonly active = signal(0);
  private readonly names = signal<readonly string[]>([]);

  protected readonly matches = computed(() => {
    const open = this.query();
    if (!open) {
      return [];
    }
    return this.names().filter(name => name.includes(open.query));
  });
  protected readonly open = computed(() => this.query() !== null);
  protected readonly segments = computed(() => splitSegments(this.text()));
  protected readonly hasChips = computed(() => this.segments().some(segment => segment.kind === 'chip'));

  // The last value the host has: what a change is measured against, so a second save of the same text is skipped.
  private committed = '';

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['variables']) {
      this.names.set(this.variables);
    }
    if (changes['value']) {
      this.committed = this.value;
      this.text.set(storedToEditor(this.value));
      this.query.set(null);
    }
  }

  protected optionId(index: number): string {
    return `${this.uid}-option-${index}`;
  }

  protected onInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.text.set(input.value);
    this.query.set(findVariableQuery(input.value, input.selectionStart ?? input.value.length));
    this.active.set(0);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const matches = this.matches();
    const listOpen = this.open();
    switch (event.key) {
      case 'ArrowDown':
      case 'ArrowUp': {
        if (!listOpen || matches.length === 0) {
          return;
        }
        event.preventDefault();
        const step = event.key === 'ArrowDown' ? 1 : -1;
        this.active.set((this.active() + step + matches.length) % matches.length);
        return;
      }
      case 'Enter':
        if (listOpen && matches.length > 0) {
          event.preventDefault();
          this.choose(matches[this.active()] ?? matches[0]);
          return;
        }
        this.commit();
        return;
      case 'Escape':
        if (listOpen) {
          event.preventDefault();
          event.stopPropagation();
          this.query.set(null);
        }
        return;
    }
  }

  protected choose(name: string): void {
    const open = this.query();
    if (!open) {
      return;
    }
    const picked = applyVariableChoice(this.text(), open, name);
    this.text.set(picked.text);
    this.query.set(null);
    const input = this.field?.nativeElement;
    if (input) {
      input.value = picked.text;
      input.setSelectionRange(picked.caret, picked.caret);
      input.focus();
    }
  }

  protected commit(): void {
    this.query.set(null);
    const stored = editorToStored(this.text());
    if (stored !== this.committed) {
      this.committed = stored;
      this.valueChange.emit(stored);
    }
  }
}
