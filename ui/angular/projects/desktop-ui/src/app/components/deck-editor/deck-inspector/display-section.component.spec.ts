import { provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { ActionButtonData, GridWidget, WidgetType } from '@macro-deck/runtime';
import { VariableService } from '@shared';

import { ScriptService } from '../../../services/script.service';

import { DisplaySectionComponent } from './display-section.component';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

function widget(data: ActionButtonData): GridWidget {
  return { id: 'd1', x: 0, y: 0, w: 1, h: 1, type: WidgetType.ActionButton, data } as unknown as GridWidget;
}

describe('DisplaySectionComponent', () => {
  let fixture: ComponentFixture<DisplaySectionComponent>;
  let changes: { widgetId: string; changes: Partial<ActionButtonData> }[];
  let data: ActionButtonData;
  let scripts: ReturnType<typeof signal<{ id: string; name: string }[]>>;

  beforeEach(() => {
    scripts = signal([{ id: 'g1', name: 'Disk' }, { id: 'g2', name: 'Uptime' }]);
    TestBed.configureTestingModule({
      imports: [DisplaySectionComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: VariableService, useValue: { visibleForContext: () => [{ name: 'cpu' }, { name: 'ram' }] } },
        { provide: ScriptService, useFactory: () => ({ sortedScripts: scripts, loadScripts: () => Promise.resolve() }) },
      ],
    });
    fixture = TestBed.createComponent(DisplaySectionComponent);
    changes = [];
    fixture.componentInstance.displayChange.subscribe(c => changes.push(c));
    data = { preset: 'display', displayMode: 'text', label: 'A', fontSize: 16, labelX: 0, labelY: 50 };
    show(data);
  });

  function show(next: ActionButtonData): void {
    data = next;
    fixture.componentRef.setInput('widget', widget(next));
    fixture.detectChanges();
  }

  const host = (): HTMLElement => fixture.nativeElement;
  const q = <T extends HTMLElement>(selector: string): T | null => host().querySelector<T>(selector);
  const radios = (): HTMLElement[] => Array.from(host().querySelectorAll<HTMLElement>('[data-group="mode"] [role="radio"]'));
  const sources = (): HTMLElement[] => Array.from(host().querySelectorAll<HTMLElement>('[data-group="source"] [role="radio"]'));
  const texts = (selector: string): string[] =>
    Array.from(host().querySelectorAll(selector)).map(e => e.textContent!.trim());

  function commit(input: HTMLInputElement, value: string): void {
    input.value = value;
    input.setSelectionRange(value.length, value.length);
    input.dispatchEvent(new Event('input', { bubbles: true }));
    input.dispatchEvent(new Event('blur'));
    fixture.detectChanges();
  }

  describe('what it shows', () => {
    it('offers Text, Image, Value and Progress, with the current one selected', () => {
      expect(radios().map(r => r.textContent!.trim())).toEqual(['Text', 'Image', 'Value', 'Progress']);
      expect(radios().map(r => r.getAttribute('aria-checked'))).toEqual(['true', 'false', 'false', 'false']);
    });

    it('choosing a mode writes displayMode', () => {
      radios()[2].click();
      radios()[1].click();
      radios()[3].click();

      expect(changes.map(c => c.changes)).toEqual([
        { displayMode: 'value' }, { displayMode: 'image' }, { displayMode: 'progress' },
      ]);
      expect(changes[0].widgetId).toBe('d1');
    });

    it('choosing the mode that is already selected writes nothing', () => {
      radios()[0].click();

      expect(changes).toEqual([]);
    });

    it('Text shows the lines and no value field', () => {
      expect(q('[data-section="lines"]')).not.toBeNull();
      expect(q('[data-field="value"]')).toBeNull();
      expect(q('[data-field="file"]')).toBeNull();
    });

    it('Image shows the file path with its help, writes displayValue, and hides the lines', () => {
      show({ ...data, displayMode: 'image', displayValue: '' });

      expect(q('[data-section="lines"]')).toBeNull();
      expect(texts('[data-field="file"] label')).toEqual(['File path']);
      expect(host().textContent).toContain('Only files on this PC. Up to 5 MB.');

      commit(q<HTMLInputElement>('[data-field="file"] input')!, 'C:\\pics\\cat.png');
      expect(changes.at(-1)!.changes).toEqual({ displayValue: 'C:\\pics\\cat.png' });
    });

    it('Value shows the Value field and saves chips as variables', () => {
      show({ ...data, displayMode: 'value', displayValue: '' });

      expect(q('[data-field="value"]')).not.toBeNull();
      expect(q<HTMLInputElement>('[data-field="value"] input')!.getAttribute('aria-label')).toBe('Value');
      expect(host().textContent).not.toContain('A number from 0 to 100.');

      commit(q<HTMLInputElement>('[data-field="value"] input')!, '{cpu}');
      expect(changes.at(-1)!.changes).toEqual({ displayValue: '{{ vars.cpu }}' });
    });

    it('Progress shows the Value field with the 0 to 100 help', () => {
      show({ ...data, displayMode: 'progress', displayValue: '{{ vars.ram }}' });

      expect(q('[data-field="value"]')).not.toBeNull();
      expect(host().textContent).toContain('A number from 0 to 100.');
      expect(q<HTMLInputElement>('[data-field="value"] input')!.value).toBe('{ram}');
    });
  });

  describe('lines', () => {
    it('starts with one line named Line 1, with no remove button', () => {
      expect(texts('[data-line] .line-name')).toEqual(['Line 1']);
      expect(q('[data-line] [aria-label^="Remove line"]')).toBeNull();
    });

    it('Add line adds a secondary line and stacks every line on the left edge', () => {
      q<HTMLButtonElement>('[data-action="add-line"]')!.click();
      const added = changes.at(-1)!.changes;

      expect(added.labelX).toBe(0);
      expect(added.labelY).toBe(0);
      expect(added.extraLabels!.length).toBe(1);
      expect(added.extraLabels![0]).toEqual(jasmine.objectContaining({ label: '', fontSize: 11, labelX: 0, labelY: 100 }));
    });

    it('hides Add line at four lines', () => {
      show({
        ...data,
        extraLabels: [
          { id: 'a', label: 'B', fontSize: 11 }, { id: 'b', label: 'C', fontSize: 11 }, { id: 'c', label: 'D', fontSize: 11 },
        ],
      });

      expect(texts('[data-line] .line-name')).toEqual(['Line 1', 'Line 2', 'Line 3', 'Line 4']);
      expect(q('[data-action="add-line"]')).toBeNull();
    });

    it('Remove line N takes that line out and restacks the rest', () => {
      show({ ...data, extraLabels: [{ id: 'a', label: 'B', fontSize: 11 }, { id: 'b', label: 'C', fontSize: 11 }] });

      q<HTMLButtonElement>('[aria-label="Remove line 2"]')!.click();

      const removed = changes.at(-1)!.changes;
      expect(removed.extraLabels!.map(l => l.label)).toEqual(['C']);
      expect([removed.labelY, removed.extraLabels![0].labelY]).toEqual([0, 100]);
    });

    it('Large and Secondary set the font size of their own line', () => {
      show({ ...data, extraLabels: [{ id: 'a', label: 'B', fontSize: 11 }] });
      const lines = Array.from(host().querySelectorAll<HTMLElement>('[data-line]'));

      lines[0].querySelectorAll<HTMLElement>('[aria-pressed]')[1].click();
      lines[1].querySelectorAll<HTMLElement>('[aria-pressed]')[0].click();

      expect(changes[0].changes).toEqual({ fontSize: 11 });
      expect(changes[1].changes.extraLabels![0].fontSize).toBe(16);
    });

    it('marks the current size as pressed', () => {
      show({ ...data, extraLabels: [{ id: 'a', label: 'B', fontSize: 11 }] });
      const pressed = Array.from(host().querySelectorAll<HTMLElement>('[data-line]'))
        .map(l => Array.from(l.querySelectorAll('[aria-pressed]')).map(b => b.getAttribute('aria-pressed')));

      expect(pressed).toEqual([['true', 'false'], ['false', 'true']]);
    });

    it('editing the text of a line writes it, with chips saved as variables', () => {
      commit(q<HTMLInputElement>('[data-line] input')!, 'CPU {cpu}');

      expect(changes.at(-1)!.changes).toEqual({ label: 'CPU {{ vars.cpu }}' });
    });
  });

  describe('data from', () => {
    const select = (part: string): HTMLSelectElement | null => q<HTMLSelectElement>(`#display-d1-${part}`);

    function choose(el: HTMLSelectElement, value: string): void {
      el.value = value;
      el.dispatchEvent(new Event('change', { bubbles: true }));
      fixture.detectChanges();
    }

    it('offers Variables and Script, and a missing source counts as Variables', () => {
      expect(sources().map(r => r.textContent!.trim())).toEqual(['Variables', 'Script']);
      expect(sources().map(r => r.getAttribute('aria-checked'))).toEqual(['true', 'false']);
      expect(q('[data-field="script"]')).toBeNull();
    });

    it('choosing Script writes displaySource and shows the script controls', () => {
      sources()[1].click();
      expect(changes.at(-1)!.changes).toEqual({ displaySource: 'script' });

      show({ ...data, displaySource: 'script' });
      expect(sources().map(r => r.getAttribute('aria-checked'))).toEqual(['false', 'true']);
      expect(q('[data-field="script"]')).not.toBeNull();
    });

    it('going back to Variables writes only the source and leaves the script and interval alone', () => {
      show({ ...data, displaySource: 'script', scriptId: 'g1', scriptIntervalSeconds: 60 });

      sources()[0].click();

      expect(changes.at(-1)!.changes).toEqual({ displaySource: 'variables' });
    });

    it('lists the host scripts and writes the one picked', () => {
      show({ ...data, displaySource: 'script', scriptId: null });

      expect(Array.from(select('script')!.options).map(o => o.textContent!.trim())).toEqual(['Choose a script', 'Disk', 'Uptime']);
      choose(select('script')!, 'g2');

      expect(changes.at(-1)!.changes).toEqual({ scriptId: 'g2' });
    });

    it('offers 5 s, 30 s, 1 min and 5 min, shows 30 s when none is set, and writes the one picked', () => {
      show({ ...data, displaySource: 'script', scriptIntervalSeconds: null });

      expect(Array.from(select('interval')!.options).map(o => o.textContent!.trim())).toEqual(['5 s', '30 s', '1 min', '5 min']);
      expect(select('interval')!.value).toBe('30');
      choose(select('interval')!, '60');

      expect(changes.at(-1)!.changes).toEqual({ scriptIntervalSeconds: 60 });
    });

    it('says there are no scripts when the host has none, with no pickers', () => {
      scripts.set([]);
      show({ ...data, displaySource: 'script' });

      expect(host().textContent).toContain('No scripts yet. Create them in Scripts.');
      expect(select('script')).toBeNull();
      expect(select('interval')).toBeNull();
    });

    it('offers script in the variable picker only in Script mode', () => {
      const pickerOptions = (): string[] => {
        const input = q<HTMLInputElement>('[data-field="value"] input')!;
        input.value = '{';
        input.setSelectionRange(1, 1);
        input.dispatchEvent(new Event('input', { bubbles: true }));
        fixture.detectChanges();
        return texts('[role="option"]');
      };

      show({ ...data, displayMode: 'value', displaySource: 'variables' });
      expect(pickerOptions()).toEqual(['cpu', 'ram']);

      show({ ...data, displayMode: 'value', displaySource: 'script' });
      expect(pickerOptions()).toEqual(['cpu', 'ram', 'script']);
    });

    it('explains the picker and when the script runs, in the 14px body size', () => {
      expect(host().textContent).toContain('Type { to pick a variable. With Script, the script output replaces {script}.');
      expect(host().textContent).toContain('The script runs only while the key is visible on a phone, never at rest.');
    });
  });

  describe('if there is no data', () => {
    it('saves the empty text', () => {
      commit(q<HTMLInputElement>('[data-field="empty"] input')!, 'No data');

      expect(changes.at(-1)!.changes).toEqual({ emptyText: 'No data' });
    });

    it('is there in every mode', () => {
      show({ ...data, displayMode: 'progress' });

      expect(q('[data-field="empty"]')).not.toBeNull();
    });
  });
});
