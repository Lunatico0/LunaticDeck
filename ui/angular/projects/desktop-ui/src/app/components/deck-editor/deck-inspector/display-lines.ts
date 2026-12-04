import { ActionButtonData, ButtonExtraLabel } from '@macro-deck/runtime';

// The lines of a Display are the button label plus up to three extra labels. Sizes are percentages of the cell.
export const DISPLAY_MAX_LINES = 4;
export const DISPLAY_LARGE_FONT = 16;
export const DISPLAY_SMALL_FONT = 11;

export type DisplayLineSize = 'large' | 'small';

export interface DisplayLine {
  readonly text: string;
  readonly size: DisplayLineSize;
}

type Changes = Partial<ActionButtonData>;

// Halfway between the two sizes: below it the line reads as Secondary.
const SMALL_BELOW = (DISPLAY_LARGE_FONT + DISPLAY_SMALL_FONT) / 2;

function sizeOf(fontSize: number | undefined): DisplayLineSize {
  return fontSize !== undefined && fontSize < SMALL_BELOW ? 'small' : 'large';
}

function fontOf(size: DisplayLineSize): number {
  return size === 'small' ? DISPLAY_SMALL_FONT : DISPLAY_LARGE_FONT;
}

function extrasOf(data: ActionButtonData): ButtonExtraLabel[] {
  return data.extraLabels ?? [];
}

/** Y position, in percent, of line `index` out of `count`: a single line in the middle, several stacked top to bottom. */
export function stackY(index: number, count: number): number {
  return count <= 1 ? 50 : Math.round((index / (count - 1)) * 100);
}

export function lineCount(data: ActionButtonData): number {
  return 1 + extrasOf(data).length;
}

export function readLines(data: ActionButtonData): DisplayLine[] {
  return [
    { text: data.label ?? '', size: sizeOf(data.fontSize) },
    ...extrasOf(data).map(extra => ({ text: extra.label ?? '', size: sizeOf(extra.fontSize) })),
  ];
}

// Every line goes to the left edge and the lines are spread over the height of the cell.
function restack(extras: ButtonExtraLabel[]): Changes {
  const count = 1 + extras.length;
  return {
    labelX: 0,
    labelY: stackY(0, count),
    extraLabels: extras.map((extra, i) => ({ ...extra, labelX: 0, labelY: stackY(i + 1, count) })),
  };
}

function freshId(extras: readonly ButtonExtraLabel[]): string {
  const taken = new Set(extras.map(extra => extra.id));
  let n = extras.length + 1;
  while (taken.has(`display-line-${n}`)) {
    n++;
  }
  return `display-line-${n}`;
}

/** The changes that append an empty secondary line, or null when there are already four. */
export function addLine(data: ActionButtonData): Changes | null {
  if (lineCount(data) >= DISPLAY_MAX_LINES) {
    return null;
  }
  const extras = extrasOf(data);
  return restack([...extras, { id: freshId(extras), label: '', fontSize: DISPLAY_SMALL_FONT }]);
}

/** The changes that remove line `index` (1 to 3). The first line cannot be removed: null. */
export function removeLine(data: ActionButtonData, index: number): Changes | null {
  const extras = extrasOf(data);
  if (index < 1 || index > extras.length) {
    return null;
  }
  return restack(extras.filter((_extra, i) => i !== index - 1));
}

export function setLineText(data: ActionButtonData, index: number, text: string): Changes {
  if (index === 0) {
    return { label: text };
  }
  return { extraLabels: extrasOf(data).map((extra, i) => i === index - 1 ? { ...extra, label: text } : extra) };
}

export function setLineSize(data: ActionButtonData, index: number, size: DisplayLineSize): Changes {
  if (index === 0) {
    return { fontSize: fontOf(size) };
  }
  return { extraLabels: extrasOf(data).map((extra, i) => i === index - 1 ? { ...extra, fontSize: fontOf(size) } : extra) };
}
