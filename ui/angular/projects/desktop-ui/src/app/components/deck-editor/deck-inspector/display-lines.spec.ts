import { ActionButtonData } from '@macro-deck/runtime';

import {
  DISPLAY_LARGE_FONT,
  DISPLAY_MAX_LINES,
  DISPLAY_SMALL_FONT,
  addLine,
  lineCount,
  readLines,
  removeLine,
  setLineSize,
  setLineText,
  stackY,
} from './display-lines';

function apply(data: ActionButtonData, changes: Partial<ActionButtonData> | null): ActionButtonData {
  return changes ? { ...data, ...changes } : data;
}

describe('display lines', () => {
  it('stacks one line in the middle and several from the top to the bottom', () => {
    expect(stackY(0, 1)).toBe(50);
    expect([0, 1].map(i => stackY(i, 2))).toEqual([0, 100]);
    expect([0, 1, 2].map(i => stackY(i, 3))).toEqual([0, 50, 100]);
    expect([0, 1, 2, 3].map(i => stackY(i, 4))).toEqual([0, 33, 67, 100]);
  });

  describe('readLines', () => {
    it('always gives at least one line, even for a button with no label', () => {
      expect(readLines({})).toEqual([{ text: '', size: 'large' }]);
      expect(lineCount({})).toBe(1);
    });

    it('reads the label and the extra labels, with their size', () => {
      const data: ActionButtonData = {
        label: 'A', fontSize: DISPLAY_LARGE_FONT,
        extraLabels: [{ id: 'x', label: 'B', fontSize: DISPLAY_SMALL_FONT }],
      };

      expect(readLines(data)).toEqual([{ text: 'A', size: 'large' }, { text: 'B', size: 'small' }]);
    });
  });

  describe('addLine', () => {
    it('adds a secondary line and restacks every line on the left edge', () => {
      const data = apply({ label: 'A', fontSize: DISPLAY_LARGE_FONT }, addLine({ label: 'A', fontSize: DISPLAY_LARGE_FONT }));

      expect(data.label).toBe('A');
      expect(data.labelX).toBe(0);
      expect(data.labelY).toBe(0);
      expect(data.extraLabels?.length).toBe(1);
      expect(data.extraLabels![0]).toEqual(jasmine.objectContaining({
        label: '', fontSize: DISPLAY_SMALL_FONT, labelX: 0, labelY: 100,
      }));
      expect(data.extraLabels![0].id).toBeTruthy();
    });

    it('goes up to four lines and then asks for no change', () => {
      let data: ActionButtonData = { label: 'A' };
      for (let i = 1; i < DISPLAY_MAX_LINES; i++) {
        data = apply(data, addLine(data));
      }

      expect(lineCount(data)).toBe(4);
      expect([data.labelY, ...data.extraLabels!.map(l => l.labelY)]).toEqual([0, 33, 67, 100]);
      expect(new Set(data.extraLabels!.map(l => l.id)).size).toBe(3);
      expect(addLine(data)).toBeNull();
    });
  });

  describe('removeLine', () => {
    it('removes the chosen line and restacks the ones that stay', () => {
      let data: ActionButtonData = { label: 'A' };
      data = apply(data, addLine(data));
      data = apply(data, addLine(data));
      data = apply(data, setLineText(data, 1, 'B'));
      data = apply(data, setLineText(data, 2, 'C'));

      data = apply(data, removeLine(data, 1));

      expect(readLines(data).map(l => l.text)).toEqual(['A', 'C']);
      expect([data.labelY, data.extraLabels![0].labelY]).toEqual([0, 100]);
    });

    it('back to one line puts it in the middle', () => {
      let data: ActionButtonData = { label: 'A' };
      data = apply(data, addLine(data));

      data = apply(data, removeLine(data, 1));

      expect(lineCount(data)).toBe(1);
      expect(data.labelY).toBe(50);
    });

    it('never removes the first line', () => {
      expect(removeLine({ label: 'A' }, 0)).toBeNull();
    });
  });

  describe('setLineText', () => {
    it('writes line one to label and the others to their extra label', () => {
      let data: ActionButtonData = { label: '' };
      data = apply(data, addLine(data));

      data = apply(data, setLineText(data, 0, '{{ vars.a }}'));
      data = apply(data, setLineText(data, 1, 'x'));

      expect(data.label).toBe('{{ vars.a }}');
      expect(data.extraLabels![0].label).toBe('x');
    });
  });

  describe('setLineSize', () => {
    it('Large is 16 and Secondary is 11, on line one and on the others', () => {
      let data: ActionButtonData = { label: 'A', fontSize: DISPLAY_LARGE_FONT };
      data = apply(data, addLine(data));

      data = apply(data, setLineSize(data, 0, 'small'));
      data = apply(data, setLineSize(data, 1, 'large'));

      expect(data.fontSize).toBe(11);
      expect(data.extraLabels![0].fontSize).toBe(16);
      expect(readLines(data).map(l => l.size)).toEqual(['small', 'large']);
    });
  });
});
