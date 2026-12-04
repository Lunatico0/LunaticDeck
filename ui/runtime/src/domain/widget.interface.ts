import { ActionFlow, ConditionExpression } from './action-builder.interface';
import type { WidgetIconRef } from './widget-icon-ref.util';
import type { ThresholdsValue } from '../ui-config/thresholds.util';

export type ActionButtonTriggerType = 'onShortPress' | 'onLongPress' | 'onTouchStart' | 'onTouchEnd' | 'onDoublePress' | 'onStateChange';

export const DEFAULT_BUTTON_BACKGROUND_COLOR = 'var(--color-accent)';

export const DEFAULT_SLIDER_COLOR = 'var(--color-accent)';

export const WidgetType = {
  ActionButton: 'ActionButton',
  MusicPlayer: 'MusicPlayer',
  Slider: 'Slider',
  Weather: 'Weather',
  HistoryGraph: 'HistoryGraph',
  Clock: 'Clock',
  Countdown: 'Countdown',
  Stopwatch: 'Stopwatch',
  Gauges: 'Gauges',
  Battery: 'Battery',
} as const;

export type WidgetType = string;

export const BUILT_IN_WIDGET_TYPES: readonly string[] = Object.values(WidgetType);

export const DEFAULT_WIDGET_BORDER_COLOR = '#ffffff';

export const WIDGET_BORDER_WIDTH = 2;

export const BORDER_ANIMATION_PERIOD_MS = 336_000;

export type WidgetBorderStyle =
  | 'off'
  | 'static'
  | 'heartbeat'
  | 'breathing'
  | 'blink'
  | 'comet'
  | 'ants'
  | 'hue-shift'
  | 'rgb';

export const COLOR_WIDGET_BORDER_STYLES: readonly WidgetBorderStyle[] =
  ['static', 'heartbeat', 'breathing', 'blink', 'comet', 'ants'];

export interface WidgetBorder {
  style?: WidgetBorderStyle;
  color?: string;
}

export interface ResolvedWidgetBorder {
  style: Exclude<WidgetBorderStyle, 'off'>;
  color: string;
}

export function resolveWidgetBorder(border: WidgetBorder | undefined): ResolvedWidgetBorder | null {
  const style = border?.style;
  if (!style || style === 'off') {
    return null;
  }
  return { style, color: border?.color || DEFAULT_WIDGET_BORDER_COLOR };
}

export type WidgetIconFit = 'contain' | 'cover';

export interface WidgetIconDisplay {
  fit?: WidgetIconFit;
  zoom?: number;
  offsetX?: number;
  offsetY?: number;
  opacity?: number;
}

export const DEFAULT_ICON_DISPLAY: Required<WidgetIconDisplay> = {
  fit: 'contain',
  zoom: 100,
  offsetX: 0,
  offsetY: 0,
  opacity: 100,
};

export const ICON_DISPLAY_LIMITS = {
  zoom: { min: 10, max: 400 },
  offset: { min: -100, max: 100 },
  opacity: { min: 0, max: 100 },
} as const;

export interface ButtonState {
  iconId?: string;
  icon?: WidgetIconRef;
  iconDisplay?: WidgetIconDisplay;
  iconColor?: string;
  backgroundColor?: string;
  label?: string;
  labelPosition?: 'top' | 'center' | 'bottom';
  labelColor?: string;
  fontFaceId?: string;
  fontSize?: number;
  textAlign?: 'left' | 'center' | 'right';
  labelX?: number;
  labelY?: number;
  extraLabels?: ButtonExtraLabel[];
  border?: WidgetBorder;
}

export interface ButtonExtraLabel {
  id: string;
  label?: string;
  labelPosition?: 'top' | 'center' | 'bottom';
  labelColor?: string;
  fontFaceId?: string;
  fontSize?: number;
  textAlign?: 'left' | 'center' | 'right';
  labelX?: number;
  labelY?: number;
}

export interface ButtonStateDefinition {
  id: string;
  label: string;
  appearance?: ButtonState;
}

export interface ButtonStateMappingRule {
  id: string;
  stateId: string;
  when: ConditionExpression;
}

export interface ButtonStateMapping {
  rules: ButtonStateMappingRule[];
  fallbackStateId: string;
}

export interface ButtonStateProvider {
  blockId: string;
  integrationId?: string;
  actionId?: string;
  actionLabel?: string;
  states?: { id: string; label: string }[];
}

export interface ManualStateBackup {
  states: ButtonStateDefinition[];
  stateMapping?: ButtonStateMapping;
  activeStateId?: string;
}

export interface WidgetIconProvider {
  blockId: string;
  integrationId?: string;
  actionId?: string;
  actionLabel?: string;
}

export interface ActionButtonData {
  imageUrl?: string;
  label?: string;
  backgroundColor?: string;
  labelColor?: string;

  fontFaceId?: string;
  fontSize?: number;
  textAlign?: 'left' | 'center' | 'right';
  labelPosition?: 'top' | 'center' | 'bottom';

  labelX?: number;
  labelY?: number;
  extraLabels?: ButtonExtraLabel[];

  // Marks the button as a Display so the editor shows the Display inspector. Alone it changes nothing about
  // drawing; displayMode and displayValue only apply while it is 'display'.
  preset?: 'display';
  // How a Display draws displayValue. Missing or 'text' keeps the plain button.
  displayMode?: 'text' | 'image' | 'value' | 'progress';
  // A label-style template. For 'image' it is a local file path on the PC (png, jpg, gif, webp, bmp, svg; 5 MB).
  displayValue?: string;
  // Shown in place of the primary label when its template renders empty or only spaces.
  emptyText?: string;
  // Where {{ script }} comes from while preset is 'display'. Missing, null or 'variables' means variables only.
  displaySource?: 'variables' | 'script' | null;
  // The script (a GUID) run when displaySource is 'script'. Its Script-scope variable output becomes {{ script }}.
  scriptId?: string | null;
  // How often the script runs, in seconds. Missing or null means 30.
  scriptIntervalSeconds?: 5 | 30 | 60 | 300 | null;

  border?: WidgetBorder;

  // Draws icons imported from an SVG in the color of the state that shows them. Missing or null means true;
  // .ico and .png icons are never tinted by it.
  tintSvgIcons?: boolean | null;

  iconId?: string;
  icon?: WidgetIconRef;
  iconDisplay?: WidgetIconDisplay;
  iconColor?: string;

  stateMode?: boolean;
  // A press steps to the next state unless this is explicitly false, and never while a provider or a
  // mapping is authoritative.
  cycleStatesOnPress?: boolean;
  states?: ButtonStateDefinition[];
  stateMapping?: ButtonStateMapping;
  stateProvider?: ButtonStateProvider;
  manualStateBackup?: ManualStateBackup;
  activeStateId?: string;

  iconProvider?: WidgetIconProvider;

  flows?: ActionFlow[];
}

export type MusicPlayerCoverStyle = 'small' | 'full';

export interface MusicPlayerData {
  instanceId?: string;
  coverStyle?: MusicPlayerCoverStyle;
  showHeader?: boolean;
  showTitle?: boolean;
  showArtist?: boolean;
  showAlbum?: boolean;
  showTimeline?: boolean;
  showSource?: boolean;
  border?: WidgetBorder;
  flows?: ActionFlow[];
}

export interface SliderData {
  orientation: 'horizontal' | 'vertical';
  label?: string;
  color?: string;
  labelColor?: string;
  backgroundColor?: string;
  iconId?: string;
  icon?: WidgetIconRef;
  showLabel?: boolean;
  showValue?: boolean;
  border?: WidgetBorder;
  valueVariable?: string;
  min?: number;
  max?: number;
  step?: number;
  customStep?: boolean;
  thresholdsEnabled?: boolean;
  thresholds?: ThresholdsValue | null;
}

export interface WeatherData {
  instanceId?: string;
  showIcon?: boolean;
  showTemperature?: boolean;
  showCondition?: boolean;
  showLocation?: boolean;
  showForecast?: boolean;
  animateIcon?: boolean;
  forecastDays?: number;
  border?: WidgetBorder;
  flows?: ActionFlow[];
}

export interface HistoryGraphData {
  valueVariable: string;
  title?: string;
  subtitleVariable?: string;
  subtitle?: string;
  showSubtitle?: boolean;
  accentColor?: string;
  maxValue?: number;
  minValue?: number;
  historyLength?: number;
  thresholdsEnabled?: boolean;
  thresholds?: ThresholdsValue | null;
  border?: WidgetBorder;
  flows?: ActionFlow[];
}

export type ClockStyle = 'digital' | 'analog';

export type ClockHourCycle = 'auto' | '12h' | '24h';

export type ClockDateFormat = 'default' | 'day-first' | 'month-first' | 'iso' | 'long';

export type ClockDatePosition = 'below' | 'above' | 'left' | 'right';

export interface ClockData {
  style?: ClockStyle;
  timeZone?: string;
  showLabel?: boolean;
  label?: string;
  showSeconds?: boolean;
  showDate?: boolean;
  showOffset?: boolean;
  backgroundColor?: string;
  textColor?: string;
  hourCycle?: ClockHourCycle;
  leadingZero?: boolean;
  dateFormat?: ClockDateFormat;
  datePosition?: ClockDatePosition;
  border?: WidgetBorder;
  flows?: ActionFlow[];
}

export type WidgetData = ActionButtonData | MusicPlayerData | SliderData | WeatherData | HistoryGraphData
  | ClockData;

export type PinScope = 'Profile' | 'Subtree';

export interface GridWidget {
  id: string;
  folderId: string;
  x: number;
  y: number;
  w: number;
  h: number;
  type: WidgetType;
  data: WidgetData;
  isPinned?: boolean;
  pinScope?: PinScope;
}

export interface GridDimensions {
  cols: number;
  rows: number;
}

export interface CellDimensions {
  cellWidth: number;
  cellHeight: number;
  gap: number;
  padding: number;
}

export const WIDGET_REFERENCE_CELL_SIZE = 120;

export const WIDGET_REFERENCE_GAP = 12;

export const WIDGET_REFERENCE_BORDER_RADIUS = 22;
