import { ActionButtonData } from '@macro-deck/runtime';

/**
 * The palette id of the Display. It is not a widget type of the catalogue: a Display is an Action Button
 * that starts as the `display` preset, so the page maps this id to the Action Button plus the data below.
 */
export const DISPLAY_PALETTE_ID = 'lunatic.display';

/** What a new Display starts with: text mode and one empty, large line in the middle of the cell. */
export const DISPLAY_INITIAL_DATA: Partial<ActionButtonData> = {
  preset: 'display',
  displayMode: 'text',
  label: '',
  fontSize: 16,
  labelX: 0,
  labelY: 50,
};
