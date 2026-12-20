import { applyFillLines, fillLineCount, fillRoomPx } from './text-clamp';
import { createTextFitScope, textFit } from '../render/text-fit';

describe('fillLineCount', () => {
  it('counts the whole lines that fit and never fewer than one', () => {
    expect(fillLineCount(100, 20)).toBe(5);
    expect(fillLineCount(119, 20)).toBe(5);
    expect(fillLineCount(120, 20)).toBe(6);
    expect(fillLineCount(10, 20)).toBe(1);
    expect(fillLineCount(0, 20)).toBe(1);
  });

  it('absorbs a fraction of a pixel lost to rounding the room', () => {
    expect(fillLineCount(99.7, 20)).toBe(5);
  });

  it('answers null where there is no usable room or pitch', () => {
    expect(fillLineCount(Number.NaN, 20)).toBeNull();
    expect(fillLineCount(100, 0)).toBeNull();
    expect(fillLineCount(100, Number.NaN)).toBeNull();
  });
});

describe('fill lines in the DOM', () => {
  let parent: HTMLElement;
  let text: HTMLElement;

  function sizeParent(height: number): void {
    Object.defineProperty(parent, 'clientHeight', { configurable: true, value: height });
  }

  beforeEach(() => {
    parent = document.createElement('div');
    text = document.createElement('div');
    text.className = 'widget-text widget-text-clamp';
    text.style.lineHeight = '20px';
    text.style.fontSize = '16px';
    text.textContent = 'A long message';
    parent.appendChild(text);
    document.body.appendChild(parent);
  });

  afterEach(() => {
    parent.remove();
  });

  it('reads the room as the parent height without its padding', () => {
    sizeParent(110);
    parent.style.paddingTop = '4px';
    parent.style.paddingBottom = '6px';

    expect(fillRoomPx(text)).toBe(100);
  });

  it('clamps to as many lines as the parent has room for and says how many', () => {
    sizeParent(100);

    expect(applyFillLines(text, 8)).toBe(5);
    expect(text.style.getPropertyValue('-webkit-line-clamp')).toBe('5');
  });

  it('follows the room when the parent grows or shrinks', () => {
    sizeParent(100);
    applyFillLines(text, 8);
    sizeParent(60);

    expect(applyFillLines(text, 8)).toBe(3);
    expect(text.style.getPropertyValue('-webkit-line-clamp')).toBe('3');
  });

  it('keeps the backup limit where the room cannot be measured', () => {
    sizeParent(0);

    expect(applyFillLines(text, 8)).toBe(8);
    expect(text.style.getPropertyValue('-webkit-line-clamp')).toBe('8');
  });

  it('falls back to a line height of 1.2 times the size when the line height is normal', () => {
    sizeParent(96);
    text.style.lineHeight = 'normal';
    text.style.fontSize = '16px';

    expect(applyFillLines(text, 8)).toBe(5);
  });
});

describe('a fit that depends on the room of its parent', () => {
  let observers: Array<{ callback: () => void; observed: Element[] }>;
  let realObserver: unknown;
  let parent: HTMLElement;
  let text: HTMLElement;
  let height: number;

  beforeEach(() => {
    observers = [];
    realObserver = (globalThis as Record<string, unknown>)['ResizeObserver'];
    (globalThis as Record<string, unknown>)['ResizeObserver'] = function (callback: () => void) {
      const record = { callback, observed: [] as Element[] };
      observers.push(record);
      return {
        observe: (element: Element) => record.observed.push(element),
        unobserve: () => undefined,
        disconnect: () => undefined,
      };
    };
    height = 100;
    parent = document.createElement('div');
    text = document.createElement('div');
    parent.appendChild(text);
    document.body.appendChild(parent);
  });

  afterEach(() => {
    (globalThis as Record<string, unknown>)['ResizeObserver'] = realObserver;
    parent.remove();
  });

  it('observes the parent and settles again when only the height of the room changed', () => {
    const scope = createTextFitScope();
    let settled = 0;
    const fit = textFit(text, 16, undefined);
    fit.room = () => height;
    fit.settled = () => { settled++; };

    scope.keep(null, text, fit, 'sig');
    scope.settle();
    expect(settled).toBe(1);
    expect(observers[0].observed).toContain(parent);

    observers[0].callback();
    expect(settled).toBe(1);

    height = 60;
    observers[0].callback();
    expect(settled).toBe(2);
  });

  it('does not observe the parent for a fit with no room to follow', () => {
    const scope = createTextFitScope();

    scope.keep(null, text, textFit(text, 16, undefined), 'sig');

    expect(observers[0].observed).not.toContain(parent);
  });
});
