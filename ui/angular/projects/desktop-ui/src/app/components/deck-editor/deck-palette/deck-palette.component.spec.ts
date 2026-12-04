import { WritableSignal, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { WidgetType } from '@macro-deck/runtime';
import { WidgetTypeCatalogService, type WidgetTypeInfo } from '@shared';

import { DeckPaletteComponent, PalettePoint } from './deck-palette.component';
import { DISPLAY_INITIAL_DATA, DISPLAY_PALETTE_ID } from './display-preset';
import { provideLocalizationTesting } from '../../../../testing/localization-test-support';

function info(id: string, name: string): WidgetTypeInfo {
  return {
    id, providerId: 'p', isBuiltIn: true, name, description: '', defaultData: '{}',
    supportsConfigUi: false, configUiModelVersion: 0,
  } as unknown as WidgetTypeInfo;
}

describe('DeckPaletteComponent', () => {
  let fixture: ComponentFixture<DeckPaletteComponent>;
  let catalogTypes: WritableSignal<WidgetTypeInfo[]>;
  let added: string[];
  let moves: PalettePoint[];
  let drops: PalettePoint[];
  let cancels: number;

  beforeEach(() => {
    const types = catalogTypes = signal<WidgetTypeInfo[]>([
      // Deliberately out of the default order: the palette sorts like the type selector does.
      info(WidgetType.Weather, 'Weather'),
      info(WidgetType.ActionButton, 'Action Button'),
      info(WidgetType.Clock, 'Clock'),
    ]);
    TestBed.configureTestingModule({
      imports: [DeckPaletteComponent],
      providers: [
        provideZonelessChangeDetection(),
        ...provideLocalizationTesting(),
        { provide: WidgetTypeCatalogService, useValue: { types, load: () => Promise.resolve() } },
      ],
    });
    fixture = TestBed.createComponent(DeckPaletteComponent);
    added = [];
    moves = [];
    drops = [];
    cancels = 0;
    fixture.componentInstance.typeAdd.subscribe(t => added.push(t));
    fixture.componentInstance.dragMove.subscribe(p => moves.push(p));
    fixture.componentInstance.dragDrop.subscribe(p => drops.push(p));
    fixture.componentInstance.dragCancel.subscribe(() => cancels++);
    fixture.detectChanges();
  });

  const host = (): HTMLElement => fixture.nativeElement;
  const items = (): HTMLButtonElement[] => Array.from(host().querySelectorAll<HTMLButtonElement>('button.palette-item'));

  function pointer(target: EventTarget, type: string, x: number, y: number): void {
    target.dispatchEvent(new PointerEvent(type, {
      bubbles: true, cancelable: true, clientX: x, clientY: y, button: 0, pointerId: 1, isPrimary: true,
    }));
  }

  it('shows the heading and one button per catalogue type, in the type selector order, with icon and name', () => {
    expect(host().querySelector('h2')?.textContent?.trim()).toBe('Add to the grid');
    expect(items().map(b => b.getAttribute('data-type-id'))).toEqual(
      [WidgetType.ActionButton, DISPLAY_PALETTE_ID, WidgetType.Clock, WidgetType.Weather]);
    expect(items()[0].textContent).toContain('Action Button');
    expect(items()[0].getAttribute('aria-label')).toBe('Action Button');
    expect(items()[0].querySelector('.icon')).not.toBeNull();
  });

  it('offers the Display right after the Action Button, with a screen icon and its own name', () => {
    const display = items()[1];

    expect(display.getAttribute('aria-label')).toBe('Display');
    expect(display.textContent).toContain('Display');
    expect(display.querySelector('.icon-device-desktop')).not.toBeNull();
  });

  it('offers no Display when the catalogue has no Action Button to build it on', () => {
    catalogTypes.set([info(WidgetType.Clock, 'Clock')]);
    fixture.detectChanges();

    expect(items().map(b => b.getAttribute('data-type-id'))).toEqual([WidgetType.Clock]);
  });

  it('tapping the Display asks to add the Display, not a plain Action Button', () => {
    items()[1].click();

    expect(added).toEqual([DISPLAY_PALETTE_ID]);
  });

  it('dragging the Display reports the Display id and shows its name on the ghost', () => {
    pointer(items()[1], 'pointerdown', 10, 10);
    pointer(document, 'pointermove', 60, 80);
    fixture.detectChanges();

    expect(moves.at(-1)).toEqual({ type: DISPLAY_PALETTE_ID, x: 60, y: 80 });
    expect(host().querySelector('.palette-ghost')?.textContent).toContain('Display');
    pointer(document, 'pointerup', 60, 80);
    expect(drops).toEqual([{ type: DISPLAY_PALETTE_ID, x: 60, y: 80 }]);
  });

  it('the Display starts as a display button with a single empty line', () => {
    expect(DISPLAY_INITIAL_DATA).toEqual(jasmine.objectContaining({
      preset: 'display', displayMode: 'text', label: '', labelX: 0, labelY: 50,
    }));
  });

  it('a click, which is also Enter or Space on the button, asks to add that type', () => {
    items()[2].click();

    expect(added).toEqual([WidgetType.Clock]);
  });

  describe('dragging an item with the pointer', () => {
    it('reports where the pointer is once it moves past the threshold, and the drop where it is released', () => {
      pointer(items()[3], 'pointerdown', 10, 10);
      pointer(document, 'pointermove', 60, 80);
      pointer(document, 'pointermove', 70, 90);
      pointer(document, 'pointerup', 70, 90);

      expect(moves.at(-1)).toEqual({ type: WidgetType.Weather, x: 70, y: 90 });
      expect(drops).toEqual([{ type: WidgetType.Weather, x: 70, y: 90 }]);
      expect(cancels).toBe(0);
    });

    it('a drag does not also count as a tap', () => {
      pointer(items()[0], 'pointerdown', 10, 10);
      pointer(document, 'pointermove', 60, 80);
      pointer(document, 'pointerup', 60, 80);
      items()[0].click();

      expect(added).toEqual([]);
    });

    it('a press that barely moves is still a tap: no drag is reported', () => {
      pointer(items()[0], 'pointerdown', 10, 10);
      pointer(document, 'pointermove', 12, 11);
      pointer(document, 'pointerup', 12, 11);
      items()[0].click();

      expect(moves).toEqual([]);
      expect(drops).toEqual([]);
      expect(added).toEqual([WidgetType.ActionButton]);
    });

    it('Escape cancels the drag and the release afterwards drops nothing', () => {
      pointer(items()[0], 'pointerdown', 10, 10);
      pointer(document, 'pointermove', 60, 80);
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      pointer(document, 'pointerup', 60, 80);

      expect(cancels).toBe(1);
      expect(drops).toEqual([]);
    });
  });
});
