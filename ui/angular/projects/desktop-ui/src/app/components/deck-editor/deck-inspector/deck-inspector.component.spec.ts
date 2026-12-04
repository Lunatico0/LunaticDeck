import { Component, EventEmitter, Input, Output, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { By } from '@angular/platform-browser';

import { ActionButtonData, ActionFlow, ButtonStateDefinition, GridRect, GridWidget, WidgetIconRef, WidgetType, iconPackRef } from '@macro-deck/runtime';
import { IconImageService, VariableService, WidgetTypeCatalogService, type WidgetTypeInfo } from '@shared';
import { IconPickerDialogComponent } from '../../icon-picker-dialog/icon-picker-dialog.component';
import { IconModel, IconPackModel, IconPackService } from '../../../services/icon-pack.service';

import { DeckInspectorComponent } from './deck-inspector.component';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

function info(id: string, name: string): WidgetTypeInfo {
  return {
    id, providerId: 'p', isBuiltIn: true, name, description: '', defaultData: '{}',
    supportsConfigUi: false, configUiModelVersion: 0,
  } as unknown as WidgetTypeInfo;
}

// The real dialog needs the whole icon stack; the inspector only hands it a target and a state and listens.
@Component({ selector: 'shared-icon-picker-dialog', standalone: true, template: '' })
class StubIconPickerDialogComponent {
  @Input() targetName = '';
  @Input() stateName = '';
  @Output() iconPicked = new EventEmitter<IconModel>();
  @Output() closed = new EventEmitter<void>();
}

function packIcon(id: string, name: string): IconModel {
  return { id, packId: 'p1', name, isAnimated: false, processingState: 'Ready', availableSizes: [128] };
}

describe('DeckInspectorComponent', () => {
  let fixture: ComponentFixture<DeckInspectorComponent>;
  let component: DeckInspectorComponent;
  let colsEmitted: number[];
  let rowsEmitted: number[];
  let added: string[];

  beforeEach(() => {
    const types = signal<WidgetTypeInfo[]>([
      info(WidgetType.ActionButton, 'Action Button'),
      info(WidgetType.Clock, 'Clock'),
    ]);
    TestBed.configureTestingModule({
      imports: [DeckInspectorComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: WidgetTypeCatalogService, useValue: { types, load: () => Promise.resolve() } },
        { provide: IconImageService, useValue: { getIconUrl: (id: string | undefined) => (id ? `http://host/${id}.webp` : null) } },
        { provide: VariableService, useValue: { visibleForContext: () => [] } },
        {
          provide: IconPackService,
          useValue: {
            packs: signal<IconPackModel[]>([{ id: 'p1', name: 'Lucide' } as IconPackModel]),
            loadPacks: () => Promise.resolve(),
            iconsFor: () => signal([packIcon('old', 'Volume'), packIcon('new', 'Mute')]).asReadonly(),
          },
        },
      ],
    });
    TestBed.overrideComponent(DeckInspectorComponent, {
      remove: { imports: [IconPickerDialogComponent] },
      add: { imports: [StubIconPickerDialogComponent] },
    });
    fixture = TestBed.createComponent(DeckInspectorComponent);
    component = fixture.componentInstance;
    colsEmitted = [];
    rowsEmitted = [];
    added = [];
    component.colsChange.subscribe(v => colsEmitted.push(v));
    component.rowsChange.subscribe(v => rowsEmitted.push(v));
    component.typeAdd.subscribe(t => added.push(t));
    fixture.componentRef.setInput('cols', 5);
    fixture.componentRef.setInput('rows', 3);
    fixture.componentRef.setInput('minCols', 3);
    fixture.componentRef.setInput('maxCols', 9);
    fixture.componentRef.setInput('minRows', 2);
    fixture.componentRef.setInput('maxRows', 5);
    fixture.detectChanges();
  });

  const host = (): HTMLElement => fixture.nativeElement;
  const button = (label: string): HTMLButtonElement =>
    host().querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`)!;

  it('shows the palette with the catalogue types and the Grid block with its columns and rows', () => {
    expect(host().querySelector('app-deck-palette')).not.toBeNull();
    expect(host().querySelectorAll('button.palette-item').length).toBe(3);
    expect(host().querySelector('.grid-block h2')?.textContent?.trim()).toBe('Grid');
    expect(host().querySelector('[data-grid-value="cols"]')?.textContent?.trim()).toBe('5');
    expect(host().querySelector('[data-grid-value="rows"]')?.textContent?.trim()).toBe('3');
  });

  it('passes a palette tap up', () => {
    host().querySelector<HTMLButtonElement>('button.palette-item')!.click();

    expect(added).toEqual([WidgetType.ActionButton]);
  });

  it('the plus and minus buttons ask for one column or row more or less', () => {
    button('More columns').click();
    button('Fewer columns').click();
    button('More rows').click();
    button('Fewer rows').click();

    expect(colsEmitted).toEqual([6, 4]);
    expect(rowsEmitted).toEqual([4, 2]);
  });

  it('disables a button at the host limit, so it cannot go past it', () => {
    fixture.componentRef.setInput('cols', 9);
    fixture.componentRef.setInput('rows', 2);
    fixture.detectChanges();

    expect(button('More columns').disabled).toBeTrue();
    expect(button('Fewer rows').disabled).toBeTrue();
    expect(button('Fewer columns').disabled).toBeFalse();
    button('More columns').click();
    expect(colsEmitted).toEqual([]);
  });

  it('disables both buttons of an axis the device fixes, and says why', () => {
    fixture.componentRef.setInput('colsLocked', true);
    fixture.componentRef.setInput('lockNote', 'Fixed by the Phone');
    fixture.detectChanges();

    expect(button('More columns').disabled).toBeTrue();
    expect(button('Fewer columns').disabled).toBeTrue();
    expect(button('More rows').disabled).toBeFalse();
    expect(host().querySelector('.lock-note')?.textContent).toContain('Fixed by the Phone');
  });

  it('keeps the overview while the page has not handed over the selected widget', () => {
    const hint = (): string | undefined => host().querySelector('.nothing-selected')?.textContent?.trim();
    expect(hint()).toBe('Tap a widget on the grid to edit it.');

    fixture.componentRef.setInput('selectionCount', 1);
    fixture.detectChanges();

    expect(hint()).toBe('Tap a widget on the grid to edit it.');
    expect(host().querySelector('app-deck-palette')).not.toBeNull();
  });

  describe('with a widget selected', () => {
    let committed: ReadonlyMap<string, GridRect>[];
    let edited: GridWidget[];
    let deleted: string[];
    let deletedSelection: number;

    function gridWidget(id: string, x: number, y: number, w: number, h: number, extra: Partial<GridWidget> = {}): GridWidget {
      return { id, folderId: 'f1', x, y, w, h, type: WidgetType.Clock, data: {}, ...extra } as unknown as GridWidget;
    }

    const select = (selected: GridWidget, all: GridWidget[]): void => {
      fixture.componentRef.setInput('widgets', all);
      fixture.componentRef.setInput('selectedWidget', selected);
      fixture.componentRef.setInput('selectionCount', 1);
      fixture.detectChanges();
    };

    const byText = (text: string): HTMLButtonElement | undefined =>
      Array.from(host().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim() === text);

    beforeEach(() => {
      committed = [];
      edited = [];
      deleted = [];
      deletedSelection = 0;
      fixture.componentRef.setInput('minCols', 1);
      fixture.componentRef.setInput('minRows', 1);
      component.layoutCommit.subscribe(c => committed.push(c));
      component.widgetEdit.subscribe(w => edited.push(w));
      component.widgetDelete.subscribe(id => deleted.push(id));
      component.selectionDelete.subscribe(() => deletedSelection++);
    });

    it('shows the type name, the Width and Height steppers, More options and Delete widget', () => {
      const a = gridWidget('a', 0, 0, 2, 1);
      select(a, [a]);

      expect(host().querySelector('.widget-title')?.textContent?.trim()).toBe('Clock');
      expect(host().querySelector('[data-size-value="w"]')?.textContent?.trim()).toBe('2');
      expect(host().querySelector('[data-size-value="h"]')?.textContent?.trim()).toBe('1');
      expect(button('More width')).not.toBeNull();
      expect(button('Less height')).not.toBeNull();
      expect(byText('More options')).toBeDefined();
      expect(byText('Delete widget')).toBeDefined();
      expect(host().querySelector('app-deck-palette')).toBeNull();
    });

    it('Width plus with free room asks to commit the widget one column wider', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      const b = gridWidget('b', 3, 0, 1, 1);
      select(a, [a, b]);

      button('More width').click();

      expect(committed.length).toBe(1);
      expect(committed[0].get('a')).toEqual({ x: 0, y: 0, w: 2, h: 1 });
      expect(host().querySelector('.fit-note')?.textContent?.trim()).toBe('');
    });

    it('Height plus with free room asks to commit the widget one row taller', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      select(a, [a]);

      button('More height').click();

      expect(committed[0].get('a')).toEqual({ x: 0, y: 0, w: 1, h: 2 });
    });

    it('Width plus into a neighbour commits nothing and says it does not fit', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      const b = gridWidget('b', 1, 0, 1, 1);
      select(a, [a, b]);

      button('More width').click();
      fixture.detectChanges();

      expect(committed).toEqual([]);
      const note = host().querySelector('.fit-note');
      expect(note?.getAttribute('role')).toBe('status');
      expect(note?.textContent).toContain("Doesn't fit");
      expect(button('More width').disabled).toBeFalse();
    });

    it('clears the note when another widget is selected', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      const b = gridWidget('b', 1, 0, 1, 1);
      select(a, [a, b]);
      button('More width').click();
      fixture.detectChanges();

      select(b, [a, b]);

      expect(host().querySelector('.fit-note')?.textContent?.trim()).toBe('');
    });

    it('keeps the note when the same widget comes back as a new object after a save', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      const b = gridWidget('b', 1, 0, 1, 1);
      select(a, [a, b]);
      button('More width').click();
      fixture.detectChanges();

      select({ ...a }, [{ ...a }, b]);

      expect(host().querySelector('.fit-note')?.textContent).toContain("Doesn't fit");
    });

    it('stops Less at 1 and More at the grid edge or the host span limit', () => {
      const a = gridWidget('a', 4, 2, 1, 1);
      select(a, [a]);

      expect(button('Less width').disabled).toBeTrue();
      expect(button('Less height').disabled).toBeTrue();
      expect(button('More width').disabled).toBeTrue();
      expect(button('More height').disabled).toBeTrue();

      const c = gridWidget('c', 0, 0, 2, 1);
      fixture.componentRef.setInput('maxWidgetCols', 2);
      select(c, [c]);
      expect(button('More width').disabled).toBeTrue();
      expect(button('More height').disabled).toBeFalse();
    });

    it('Less width commits the narrower rect', () => {
      const a = gridWidget('a', 1, 1, 3, 2);
      select(a, [a]);

      button('Less width').click();

      expect(committed[0].get('a')).toEqual({ x: 1, y: 1, w: 2, h: 2 });
    });

    it('locks the steppers of a pinned widget and says why', () => {
      const a = gridWidget('a', 0, 0, 1, 1, { isPinned: true });
      select(a, [a]);

      expect(button('More width').disabled).toBeTrue();
      expect(button('More height').disabled).toBeTrue();
      expect(host().querySelector('.lock-note')?.textContent).toContain('Widget is pinned');
    });

    it('More options asks to open the full editor of the widget', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      select(a, [a]);

      byText('More options')!.click();

      expect(edited).toEqual([a]);
    });

    describe('the basics of an action button', () => {
      let labels: { widgetId: string; label: string }[];
      let icons: { widgetId: string; icon: WidgetIconRef | undefined }[];
      let stateIcons: { widgetId: string; stateId: string; icon: WidgetIconRef | undefined }[];

      function states(...defs: { id: string; label: string; icon?: WidgetIconRef }[]): ButtonStateDefinition[] {
        return defs.map(d => ({ id: d.id, label: d.label, appearance: d.icon ? { icon: d.icon } : undefined }));
      }

      function button(id: string, data: ActionButtonData, extra: Partial<GridWidget> = {}): GridWidget {
        return gridWidget(id, 0, 0, 1, 1, { type: WidgetType.ActionButton, data, ...extra });
      }

      function flowOf(...blockLabels: string[]): ActionFlow[] {
        return [{
          triggerId: 't1',
          triggerType: 'onShortPress',
          children: blockLabels.map((label, i) => ({
            id: `b${i}`, type: 'action', blockType: 'action', label, color: '#000', integrationId: 'i', actionId: `a${i}`,
          })),
        }];
      }

      const labelInput = (): HTMLInputElement => host().querySelector<HTMLInputElement>('input.label-input')!;
      const iconRows = (): HTMLElement[] => Array.from(host().querySelectorAll<HTMLElement>('.icon-row'));
      const rowName = (i: number): string | undefined => iconRows()[i]?.querySelector('.icon-name')?.textContent?.trim();
      const rowSub = (i: number): string | undefined => iconRows()[i]?.querySelector('.icon-sub')?.textContent?.trim();
      const changeButton = (i: number): HTMLButtonElement => iconRows()[i].querySelector<HTMLButtonElement>('.icon-change')!;
      const dialog = (): StubIconPickerDialogComponent | undefined =>
        fixture.debugElement.query(By.directive(StubIconPickerDialogComponent))?.componentInstance;

      beforeEach(() => {
        labels = [];
        icons = [];
        stateIcons = [];
        component.labelChange.subscribe(e => labels.push(e));
        component.iconChange.subscribe(e => icons.push(e));
        component.stateIconChange.subscribe(e => stateIcons.push(e));
      });

      it('shows the Action summary, the Label field and the Icons by state section', () => {
        const a = button('a', { label: 'Mute', flows: flowOf('Toggle mute') });
        select(a, [a]);

        expect(host().querySelector('.action-summary')?.textContent?.trim()).toBe('Toggle mute');
        expect(labelInput().value).toBe('Mute');
        expect(host().querySelector('label[for="deck-inspector-label"]')?.textContent?.trim()).toBe('Label');
        expect(host().querySelector('.icons-block .block-heading')?.textContent?.trim()).toBe('Icons by state');
        expect(byText('Change action')).toBeDefined();
      });

      it('says there is no action when the flows are empty', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        expect(host().querySelector('.action-summary')?.textContent?.trim()).toBe('No action');
      });

      it('Change action opens the full editor of the widget', () => {
        const a = button('a', { flows: flowOf('Toggle mute') });
        select(a, [a]);

        byText('Change action')!.click();

        expect(edited).toEqual([a]);
      });

      it('Enter in Label with a new value asks to save it, and with the same value asks nothing', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        labelInput().value = 'Mic';
        labelInput().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
        expect(labels).toEqual([{ widgetId: 'a', label: 'Mic' }]);

        labels.length = 0;
        labelInput().value = 'Mute';
        labelInput().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
        expect(labels).toEqual([]);
      });

      it('Enter followed by the blur it causes saves the label once', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        labelInput().value = 'Mic';
        labelInput().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
        labelInput().dispatchEvent(new Event('blur'));

        expect(labels).toEqual([{ widgetId: 'a', label: 'Mic' }]);
      });

      it('saves the same label again after the user edits the field once more', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        labelInput().value = 'Mic';
        labelInput().dispatchEvent(new Event('blur'));
        labelInput().value = 'Mi';
        labelInput().dispatchEvent(new Event('input'));
        labelInput().value = 'Mic';
        labelInput().dispatchEvent(new Event('input'));
        labelInput().dispatchEvent(new Event('blur'));

        expect(labels).toEqual([
          { widgetId: 'a', label: 'Mic' },
          { widgetId: 'a', label: 'Mic' },
        ]);
      });

      it('leaving Label saves it too, and an empty label is allowed', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        labelInput().value = '';
        labelInput().dispatchEvent(new Event('blur'));

        expect(labels).toEqual([{ widgetId: 'a', label: '' }]);
      });

      it('typing alone saves nothing', () => {
        const a = button('a', { label: 'Mute' });
        select(a, [a]);

        labelInput().value = 'Mi';
        labelInput().dispatchEvent(new Event('input'));

        expect(labels).toEqual([]);
      });

      describe('icons by state', () => {
        it('without states shows a single Normal row over the base icon, with its preview and icon name', () => {
          const a = button('a', { icon: iconPackRef('old') });
          select(a, [a]);

          expect(iconRows().length).toBe(1);
          expect(rowName(0)).toBe('Normal');
          expect(rowSub(0)).toBe('Volume');
          expect(iconRows()[0].querySelector('img')?.getAttribute('src')).toBe('http://host/old.webp');
          expect(changeButton(0).textContent?.trim()).toBe('Change');
        });

        it('looks the icon names up once, however many rows and renders there are', () => {
          const iconsFor = spyOn(TestBed.inject(IconPackService), 'iconsFor').and.callThrough();
          const a = button('a', {
            stateMode: true,
            states: states(
              { id: 's1', label: '', icon: iconPackRef('old') },
              { id: 's2', label: 'Muted', icon: iconPackRef('new') },
              { id: 's3', label: 'Third', icon: iconPackRef('old') },
            ),
          });
          select(a, [a]);
          select({ ...a }, [{ ...a }]);

          expect([0, 1, 2].map(rowSub)).toEqual(['Volume', 'Mute', 'Volume']);
          expect(iconsFor).toHaveBeenCalledTimes(1);
        });

        it('shows a dashed plus and "No icon" when the row has no icon', () => {
          const a = button('a', {});
          select(a, [a]);

          expect(iconRows()[0].querySelector('img')).toBeNull();
          expect(iconRows()[0].querySelector('.icon-plus')).not.toBeNull();
          expect(rowSub(0)).toBe('No icon');
        });

        it('reads the icon from the legacy iconId when there is no icon object', () => {
          const a = button('a', { iconId: 'legacy' });
          select(a, [a]);

          expect(iconRows()[0].querySelector('img')?.getAttribute('src')).toBe('http://host/legacy.webp');
        });

        it('falls back to a generic subtitle while the icon name is not known', () => {
          const a = button('a', { icon: iconPackRef('somewhere-else') });
          select(a, [a]);

          expect(rowSub(0)).toBe('Icon');
        });

        it('shows one row per state, the first unnamed one as Normal and later unnamed ones by number', () => {
          const a = button('a', {
            stateMode: true,
            states: states(
              { id: 's1', label: '', icon: iconPackRef('old') },
              { id: 's2', label: 'Muted', icon: iconPackRef('new') },
              { id: 's3', label: '' },
            ),
          });
          select(a, [a]);

          expect(iconRows().length).toBe(3);
          expect([0, 1, 2].map(rowName)).toEqual(['Normal', 'Muted', 'State 3']);
          expect([0, 1, 2].map(rowSub)).toEqual(['Volume', 'Mute', 'Same as Normal']);
          expect(iconRows()[2].querySelector('.icon-plus')).not.toBeNull();
        });

        it('says Same as Normal for a later state without its own icon, and keeps No icon for the first', () => {
          const a = button('a', {
            stateMode: true,
            states: states(
              { id: 's1', label: '' },
              { id: 's2', label: 'Muted' },
              { id: 's3', label: 'Own', icon: iconPackRef('new') },
            ),
          });
          select(a, [a]);

          expect([0, 1, 2].map(rowSub)).toEqual(['No icon', 'Same as Normal', 'Mute']);
        });

        describe('Tint SVG icons switch', () => {
          let changes: { widgetId: string; changes: Partial<ActionButtonData> }[];
          const tintSwitch = (): HTMLElement | null => host().querySelector<HTMLElement>('.icons-block [role="switch"]');

          beforeEach(() => {
            changes = [];
            component.displayChange.subscribe(e => changes.push(e));
          });

          it('is under the state rows, on by default, with its title and help text', () => {
            const a = button('a', { icon: iconPackRef('old') });
            select(a, [a]);

            expect(tintSwitch()).not.toBeNull();
            expect(tintSwitch()!.getAttribute('aria-checked')).toBe('true');
            expect(host().querySelector('.icons-block .tint-title')?.textContent?.trim()).toBe('Tint SVG icons');
            expect(host().querySelector('.icons-block .tint-help')?.textContent?.trim())
              .toBe('They use the state colour. .ico files show as they are.');
            expect(tintSwitch()!.getAttribute('aria-labelledby')).toBe('deck-inspector-tint-title');
          });

          it('reads off from false and on from null', () => {
            const a = button('a', { tintSvgIcons: false });
            select(a, [a]);
            expect(tintSwitch()!.getAttribute('aria-checked')).toBe('false');

            const b = button('b', { tintSvgIcons: null });
            select(b, [b]);
            expect(tintSwitch()!.getAttribute('aria-checked')).toBe('true');
          });

          it('a click asks to save the opposite value', () => {
            const a = button('a', {});
            select(a, [a]);

            tintSwitch()!.click();

            expect(changes).toEqual([{ widgetId: 'a', changes: { tintSvgIcons: false } }]);
          });

          it('leaves Space and Enter to the button, which already turns them into one click', () => {
            const a = button('a', { tintSvgIcons: false });
            select(a, [a]);

            tintSwitch()!.dispatchEvent(new KeyboardEvent('keydown', { key: ' ' }));
            tintSwitch()!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

            expect(changes).toEqual([]);

            tintSwitch()!.click();

            expect(changes).toEqual([{ widgetId: 'a', changes: { tintSvgIcons: true } }]);
          });
        });

        it('keeps the icon picker open when the same widget comes back as a new object after a save', () => {
          const a = button('a', { label: 'Mute' });
          select(a, [a]);
          changeButton(0).click();
          fixture.detectChanges();
          expect(dialog()).toBeTruthy();

          const saved = button('a', { label: 'Mute' });
          select(saved, [saved]);

          expect(dialog()).toBeTruthy();
        });

        it('closes the icon picker when another widget is selected', () => {
          const a = button('a', { label: 'Mute' });
          const b = button('b', { label: 'Play' });
          select(a, [a, b]);
          changeButton(0).click();
          fixture.detectChanges();
          expect(dialog()).toBeTruthy();

          select(b, [a, b]);

          expect(dialog()).toBeUndefined();
        });

        it('keeps the single Normal row over the base icon when state mode has no states yet', () => {
          const a = button('a', { stateMode: true, states: [], icon: iconPackRef('old') });
          select(a, [a]);

          expect(iconRows().length).toBe(1);
          expect(rowName(0)).toBe('Normal');
          expect(rowSub(0)).toBe('Volume');
        });

        it('does not show the old note that the icon changes with the state', () => {
          const a = button('a', { stateMode: true, states: states({ id: 's1', label: '' }) });
          select(a, [a]);

          expect(host().querySelector('.icon-note')).toBeNull();
        });

        it('opens no picker until Change is pressed', () => {
          const a = button('a', {});
          select(a, [a]);

          expect(dialog()).toBeUndefined();
        });

        it('Change opens the picker for that state, titled by the button label', () => {
          const a = button('a', {
            label: 'Mute',
            stateMode: true,
            states: states({ id: 's1', label: '' }, { id: 's2', label: 'Muted' }),
          });
          select(a, [a]);

          changeButton(1).click();
          fixture.detectChanges();

          expect(dialog()).toBeDefined();
          expect(dialog()!.targetName).toBe('Mute');
          expect(dialog()!.stateName).toBe('Muted');
        });

        it('titles the picker with the widget type when the button has no label', () => {
          const a = button('a', {});
          select(a, [a]);

          changeButton(0).click();
          fixture.detectChanges();

          expect(dialog()!.targetName).toBe('Action Button');
          expect(dialog()!.stateName).toBe('Normal');
        });

        it('a pick on a state asks to save that state icon, and closes the picker', () => {
          const a = button('a', {
            stateMode: true,
            states: states({ id: 's1', label: '', icon: iconPackRef('old') }, { id: 's2', label: 'Muted' }),
          });
          select(a, [a]);

          changeButton(1).click();
          fixture.detectChanges();
          dialog()!.iconPicked.emit(packIcon('new', 'Mute'));
          fixture.detectChanges();

          expect(stateIcons).toEqual([{ widgetId: 'a', stateId: 's2', icon: iconPackRef('new') }]);
          expect(icons).toEqual([]);
          expect(dialog()).toBeUndefined();
        });

        it('picking the icon a state already has asks nothing', () => {
          const a = button('a', { stateMode: true, states: states({ id: 's1', label: '', icon: iconPackRef('old') }) });
          select(a, [a]);

          changeButton(0).click();
          fixture.detectChanges();
          dialog()!.iconPicked.emit(packIcon('old', 'Volume'));

          expect(stateIcons).toEqual([]);
        });

        it('a pick on the single Normal row asks to save the base icon', () => {
          const a = button('a', { icon: iconPackRef('old') });
          select(a, [a]);

          changeButton(0).click();
          fixture.detectChanges();
          dialog()!.iconPicked.emit(packIcon('new', 'Mute'));
          fixture.detectChanges();

          expect(icons).toEqual([{ widgetId: 'a', icon: iconPackRef('new') }]);
          expect(stateIcons).toEqual([]);
        });

        it('picking the base icon already set asks nothing', () => {
          const a = button('a', { icon: iconPackRef('old') });
          select(a, [a]);

          changeButton(0).click();
          fixture.detectChanges();
          dialog()!.iconPicked.emit(packIcon('old', 'Volume'));

          expect(icons).toEqual([]);
        });

        it('closing the picker without a choice saves nothing and removes it', () => {
          const a = button('a', {});
          select(a, [a]);

          changeButton(0).click();
          fixture.detectChanges();
          dialog()!.closed.emit();
          fixture.detectChanges();

          expect(dialog()).toBeUndefined();
          expect(icons).toEqual([]);
          expect(stateIcons).toEqual([]);
        });

        it('locks every Change button while an icon provider owns the icon', () => {
          const a = button('a', { iconProvider: { blockId: 'b0' } });
          select(a, [a]);

          expect(changeButton(0).disabled).toBeTrue();
        });
      });

      it('a widget that is not an action button shows none of these blocks', () => {
        const a = gridWidget('a', 0, 0, 1, 1);
        select(a, [a]);

        expect(host().querySelector('.action-summary')).toBeNull();
        expect(labelInput()).toBeNull();
        expect(host().querySelector('.icons-block')).toBeNull();
        expect(byText('Change action')).toBeUndefined();
      });
    });

    describe('a Display', () => {
      let displayChanges: { widgetId: string; changes: Partial<ActionButtonData> }[];

      function display(extra: ActionButtonData = {}): GridWidget {
        return gridWidget('d', 0, 0, 1, 1, {
          type: WidgetType.ActionButton,
          data: { preset: 'display', displayMode: 'text', label: 'A', fontSize: 16, ...extra },
        });
      }

      beforeEach(() => {
        displayChanges = [];
        component.displayChange.subscribe(e => displayChanges.push(e));
      });

      it('is titled Display with WIDGET above it, and shows the Display sections instead of action, label and icon', () => {
        const d = display();
        select(d, [d]);

        expect(host().querySelector('.widget-title')?.textContent?.trim()).toBe('Display');
        expect(host().querySelector('.widget-eyebrow')?.textContent?.trim()).toBe('WIDGET');
        expect(host().querySelector('app-display-section')).not.toBeNull();
        expect(host().querySelector('.action-summary')).toBeNull();
        expect(host().querySelector('input.label-input')).toBeNull();
        expect(host().querySelector('shared-widget-icon-control')).toBeNull();
      });

      it('shows the Icons by state section too', () => {
        const d = display({ icon: iconPackRef('old') });
        select(d, [d]);

        expect(host().querySelector('.icons-block')).not.toBeNull();
        expect(host().querySelectorAll('.icon-row').length).toBe(1);
      });

      it('still has the size, More options and Delete widget', () => {
        const d = display();
        select(d, [d]);

        expect(host().querySelector('[data-size-value="w"]')).not.toBeNull();
        expect(byText('More options')).toBeDefined();
        byText('Delete widget')!.click();
        expect(deleted).toEqual(['d']);
      });

      it('passes what the Display sections change up, with the widget id', () => {
        const d = display();
        select(d, [d]);

        host().querySelectorAll<HTMLElement>('[role="radio"]')[2].click();

        expect(displayChanges).toEqual([{ widgetId: 'd', changes: { displayMode: 'value' } }]);
      });

      it('a plain Action Button keeps the action, label and icon blocks', () => {
        const a = gridWidget('a', 0, 0, 1, 1, { type: WidgetType.ActionButton, data: { label: 'Mute' } });
        select(a, [a]);

        expect(host().querySelector('app-display-section')).toBeNull();
        expect(host().querySelector('input.label-input')).not.toBeNull();
      });
    });

    it('Delete widget asks to delete that widget', () => {
      const a = gridWidget('a', 0, 0, 1, 1);
      select(a, [a]);

      byText('Delete widget')!.click();

      expect(deleted).toEqual(['a']);
    });

    it('with two selected it shows the count and a button that deletes the selection', () => {
      fixture.componentRef.setInput('selectedWidget', null);
      fixture.componentRef.setInput('selectionCount', 2);
      fixture.detectChanges();

      expect(host().querySelector('.selection-count')?.textContent?.trim()).toBe('2 widgets selected');
      expect(button('More width')).toBeNull();

      byText('Delete 2 widgets')!.click();

      expect(deletedSelection).toBe(1);
      expect(deleted).toEqual([]);
    });
  });
});
