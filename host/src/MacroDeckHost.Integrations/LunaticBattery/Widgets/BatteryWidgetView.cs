using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.LunaticDesign;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Errors;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// 1x1 (and any box that is neither clearly wide nor clearly tall): one device, its big ring with the percent
// below (the first pinned one, or else the lowest, BatteryWidgetLayout.Primary).
// Clearly wide: a row of rings with the percent below each. Clearly tall: a column with the percent beside each.
// More devices than places: the devices to watch plus "+N" (BatteryWidgetLayout.Fit).
// A ring is 8 segments from 12 o'clock, clockwise; Lunatic Battery says how many are lit. Nothing animates
// (rule 8). The level is never only a color (rule 9): the lit count, the bolt while charging, the percent in
// words where there is room, and the accessibility label everywhere.
//
// The Appearance values and the three other styles (BatteryWidgetView.Styles.cs) reach every draw through
// BatteryWidgetLook; with none of them set the tree is the one this file always drew.
internal static partial class BatteryWidgetView
{
	public const string Root = "lunaticBattery";

	public const int Segments = LunaticRing.Segments;

	// Rows and columns get 6 places from this many cells along their long side, 4 below it.
	private const double LargeExtent = 2.5;
	private const double WideAspect = 1.5;
	private const double TallAspect = 0.67;

	// The device glyphs arrived in the second ui.icon group.
	internal const int IconVersion = 2;

	// The ring keeps its size inside a square box grown by Pad on every side, and the bolt sits in the box's
	// top right corner. It clears the ring while Pad >= R / sqrt(2) - (R - Bolt), R being the ring's radius.
	private static readonly UiSize _kindIcon = UiSize.Capped(0.16, 20);
	private static readonly RingSize _singleRing = new(
		UiLength.Capped(0.5, 64), UiSize.Capped(0.06, 7), UiSize.Capped(0.12, 14), UiLength.Capped(0.12, 14), UiLength.Capped(0.62, 78), _kindIcon);
	private static readonly RingSize _lineRing = new(
		UiLength.Capped(0.38, 46), UiSize.Capped(0.05, 6), UiSize.Capped(0.1, 12), UiLength.Capped(0.1, 12), UiLength.Capped(0.48, 58), _kindIcon);
	private static readonly UiLength _text = UiLength.Capped(0.1, 12);
	private static readonly UiLength _minText = UiLength.Capped(0.08, 10);
	private static readonly UiLength _singleText = UiLength.Capped(0.16, 18);
	private static readonly UiLength _singleMinText = UiLength.Capped(0.1, 12);
	private static readonly UiLength _gap = UiLength.Capped(0.04, 5);

	public static UiElement Build(
		UiState<BatteryWidgetState> state,
		int cornerRadius = UiWidgetSafeArea.DefaultCornerRadius,
		BatteryWidgetLook? look = null)
	{
		ArgumentNullException.ThrowIfNull(state);

		look ??= BatteryWidgetLook.Default;
		var padding = UiWidgetSafeArea.For(cornerRadius);
		UiElement layout = look.Style switch
		{
			BatteryWidgetStyle.BigNumbers => BigNumbers(state, padding, look),
			BatteryWidgetStyle.BarList => BarList(state, padding, look),
			BatteryWidgetStyle.SingleRing => SingleRing(state, padding, look),
			_ => Current(state, padding, look)
		};

		// A layer draws its children over the whole tile, so the paint sits behind the layout and the layout still
		// picks its variant by the tile's size.
		return new UiModifier
		{
			Key = Root,
			Opacity = UiValue.From(() => state.Value.IsOpen ? 1d : LunaticPalette.OfflineOpacity),
			Child = look.BackgroundColor is { } background
				? new UiLayer
				{
					Key = "batteryTile",
					Children =
					[
						new UiStack { Key = "batteryBackground", Fill = true, Background = UiValue.Of(background) },
						layout
					]
				}
				: layout
		};
	}

	private static UiResponsive Current(UiState<BatteryWidgetState> state, UiSize padding, BatteryWidgetLook look)
	{
		return new UiResponsive
		{
			Key = "layout",
			Default = Single(state, padding, look),
			Variants =
			[
				new UiResponsiveVariant
				{
					MinAspect = WideAspect,
					MinWidth = LargeExtent,
					Content = Line("row6", state, padding, BatteryWidgetState.LargeCapacity, true, look)
				},
				new UiResponsiveVariant
				{
					MinAspect = WideAspect,
					Content = Line("row4", state, padding, BatteryWidgetState.SmallCapacity, true, look)
				},
				new UiResponsiveVariant
				{
					MaxAspect = TallAspect,
					MinHeight = LargeExtent,
					Content = Line("column6", state, padding, BatteryWidgetState.LargeCapacity, false, look)
				},
				new UiResponsiveVariant
				{
					MaxAspect = TallAspect,
					Content = Line("column4", state, padding, BatteryWidgetState.SmallCapacity, false, look)
				}
			]
		};
	}

	internal static string LevelColor(DeviceLevel level)
	{
		return LunaticRing.ColorOf(level switch
		{
			DeviceLevel.High => LunaticRingLevel.High,
			DeviceLevel.Medium => LunaticRingLevel.Medium,
			DeviceLevel.Low => LunaticRingLevel.Low,
			DeviceLevel.Charging => LunaticRingLevel.Charging,
			_ => LunaticRingLevel.Unknown
		});
	}

	internal static string KindIcon(DeviceKind kind)
	{
		return kind switch
		{
			DeviceKind.Mouse => UiIcons.DeviceMouse,
			DeviceKind.Keyboard => UiIcons.DeviceKeyboard,
			DeviceKind.Headset => UiIcons.DeviceHeadphones,
			DeviceKind.Gamepad => UiIcons.DeviceGamepad,
			_ => UiIcons.Battery
		};
	}

	// What an older reader draws instead of a version 2 glyph: the nearest version 1 one.
	internal static string FallbackKindIcon(DeviceKind kind)
	{
		return kind switch
		{
			DeviceKind.Headset => UiIcons.MusicNote,
			DeviceKind.Other => UiIcons.Zap,
			_ => UiIcons.DeviceDesktop
		};
	}

	// Segment `index` (0 at 12 o'clock, clockwise) as a closed band between the outer and the inner circle,
	// in the 0..1 box of a path shape.
	internal static string SegmentPath(int index)
	{
		return LunaticRing.SegmentPath(index);
	}

	private static UiStack Single(UiState<BatteryWidgetState> state, UiSize padding, BatteryWidgetLook look)
	{
		LunaticBatteryDevice? Device() => state.Value.Primary;

		return new UiStack
		{
			Key = "single",
			Direction = UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Message(state, look),
				new UiWhen
				{
					Key = "p0Gate",
					Condition = () => state.Value.Primary is not null,
					Content = () => new UiStack
					{
						Key = "p0",
						Direction = UiComponentDirections.Vertical,
						Align = UiComponentAlignments.Center,
						Justify = UiComponentJustify.Center,
						Gap = _gap,
						Children = [RingBox(0, Device, _singleRing, look), Percent(0, Device, _singleText, _singleMinText, look)]
					}
				}
			]
		};
	}

	private static UiStack Line(string key, UiState<BatteryWidgetState> state, UiSize padding, int capacity, bool wide, BatteryWidgetLook look)
	{
		BatteryFit Fit() => state.Value.FitFor(capacity);

		var slotDirection = wide ? UiComponentDirections.Vertical : UiComponentDirections.Horizontal;

		return new UiStack
		{
			Key = key,
			Direction = wide ? UiComponentDirections.Horizontal : UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Center,
			// Several devices spread evenly: space-between plus an empty stack at each end, so the edges get the
			// same space as between devices (the model has no space-evenly). One alone, or the message, stays centered.
			Justify = UiValue.From(() => Fit().Shown.Count > 1 ? UiComponentJustify.SpaceBetween : UiComponentJustify.Center),
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Edge("edgeStart"),
				Message(state, look),
				.. Enumerable.Range(0, capacity).Select(index => Slot(index, Fit, _lineRing, slotDirection, look)),
				More(Fit, look),
				Edge("edgeEnd")
			]
		};
	}

	private static UiStack Edge(string key)
	{
		return new UiStack { Key = key, Children = [] };
	}

	// One place: the ring, plus the percent below or beside it.
	private static UiWhen Slot(int index, Func<BatteryFit> fit, RingSize size, string direction, BatteryWidgetLook look)
	{
		LunaticBatteryDevice? Device() => fit().Shown.ElementAtOrDefault(index);

		return new UiWhen
		{
			Key = $"p{index}Gate",
			Condition = () => fit().Shown.Count > index,
			Content = () => new UiStack
			{
				Key = $"p{index}",
				Direction = direction,
				Align = UiComponentAlignments.Center,
				Justify = UiComponentJustify.Center,
				Gap = _gap,
				Children = [RingBox(index, Device, size, look), Percent(index, Device, _text, _minText, look)]
			}
		};
	}

	private sealed record RingSize(UiLength Ring, UiSize Pad, UiSize Bolt, UiLength BoltBox, UiLength Box, UiSize Kind);

	// A square layer like the Assist avatar's: the padded ring fills it, and the charging bolt goes in its top
	// right corner, outside the ring.
	private static UiModifier RingBox(int index, Func<LunaticBatteryDevice?> device, RingSize size, BatteryWidgetLook look)
	{
		return new UiModifier
		{
			Key = $"p{index}ringBox",
			Frame = new UiFrame { Width = size.Box, Height = size.Box },
			Child = new UiLayer
			{
				Key = $"p{index}boxLayer",
				Children =
				[
					new UiModifier
					{
						Key = $"p{index}ringPad",
						Padding = size.Pad,
						Child = Ring(index, device, size.Ring, size.Kind, look)
					},
					new UiStack
					{
						Key = $"p{index}boltCorner",
						Direction = UiComponentDirections.Horizontal,
						Justify = UiComponentJustify.End,
						Align = UiComponentAlignments.Start,
						Children =
						[
							new UiWhen
							{
								Key = $"p{index}boltGate",
								Condition = () => device()?.Level == DeviceLevel.Charging,
								// Its own frame: an icon alone takes the stack's whole height and centers the glyph.
								Content = () => new UiModifier
								{
									Key = $"p{index}boltFrame",
									Frame = new UiFrame { Width = size.BoltBox, Height = size.BoltBox },
									Child = new UiIcon
									{
										Key = $"p{index}bolt",
										Icon = UiIcons.Zap,
										Size = size.Bolt,
										Color = UiValue.Of(LunaticPalette.Info)
									}
								}
							}
						]
					}
				]
			}
		};
	}

	private static UiModifier Ring(int index, Func<LunaticBatteryDevice?> device, UiLength size, UiSize kindSize, BatteryWidgetLook look)
	{
		return new UiModifier
		{
			Key = $"p{index}ring",
			Frame = new UiFrame { Width = size, Height = size },
			AccessibilityLabel = UiText.Optional(() => Label(device())),
			Child = new UiLayer
			{
				Key = $"p{index}layer",
				Children =
				[
					.. Enumerable.Range(0, Segments).Select(segment => new UiShape
					{
						Key = $"p{index}seg{segment}",
						Shape = UiComponentShapes.Path,
						Path = UiValue.Of(SegmentPath(segment)),
						Color = UiValue.From(() => device() is { } lit && segment < lit.LitSegments
							? LitColor(lit.Level, look)
							: LunaticPalette.ControlEdge)
					}),
					new UiStack
					{
						Key = $"p{index}center",
						Align = UiComponentAlignments.Center,
						Justify = UiComponentJustify.Center,
						Children =
						[
							KindIcon(index, device, kindSize, look)
						]
					}
				]
			}
		};
	}

	// The device glyph. Low battery also turns it red, so it stands out with only 1 or 2 lit segments.
	private static UiIcon KindIcon(int index, Func<LunaticBatteryDevice?> device, UiSize size, BatteryWidgetLook look)
	{
		return new UiIcon
		{
			Key = $"p{index}kind",
			Icon = UiValue.From(() => KindIcon(device()?.Kind ?? DeviceKind.Other)),
			Size = size,
			Color = UiValue.From(() => KindColor(device(), look)),
			RequiredComponentVersion = IconVersion,
			Fallback = new UiIcon
			{
				Key = $"p{index}kindFallback",
				Icon = UiValue.From(() => FallbackKindIcon(device()?.Kind ?? DeviceKind.Other)),
				Size = size,
				Color = UiValue.From(() => KindColor(device(), look))
			}
		};
	}

	private static string KindColor(LunaticBatteryDevice? device, BatteryWidgetLook look)
	{
		return device?.Level == DeviceLevel.Low ? LunaticPalette.Danger : look.IconColor ?? look.Ink ?? LunaticPalette.Ink;
	}

	// The accent replaces the colors of a healthy level only: low (red) and charging stay by rule.
	private static string LitColor(DeviceLevel level, BatteryWidgetLook look)
	{
		return look.AccentColor is { } accent && level is DeviceLevel.High or DeviceLevel.Medium ? accent : LevelColor(level);
	}

	// The user's face for every run, and the user's ink where the run carries the widget's own words.
	private static UiTextRun Styled(UiTextRun run, BatteryWidgetLook look, bool ink = true)
	{
		var styled = look.FontFaceId is { } face ? run with { FontFace = UiValue.Of(face) } : run;
		return ink && look.Ink is { } color ? styled with { Color = UiValue.Of(color) } : styled;
	}

	// A text size of the style, grown or shrunk by the Appearance "Size (%)".
	private static UiLength Sz(UiLength length, BatteryWidgetLook look)
	{
		return LunaticWidgetText.Scale(length, look.FontScale);
	}

	private static UiTextRun Percent(
		int index,
		Func<LunaticBatteryDevice?> device,
		UiLength size,
		UiLength minSize,
		BatteryWidgetLook look,
		string? normalColor = null)
	{
		var normal = normalColor ?? look.Ink ?? LunaticPalette.Ink;

		// In a vertical stack a text run takes the full width, so it centers itself (the stack's Align does not).
		return Styled(new UiTextRun
		{
			Key = $"p{index}percent",
			Text = UiText.Optional(() => device()?.Percent is { } percent
				? Strings.PercentValue(percent.ToString(CultureInfo.InvariantCulture))
				: Strings.NoPercent()),
			Size = Sz(size, look),
			MinSize = Sz(minSize, look),
			Align = UiComponentAlignments.Center,
			Weight = UiComponentTextWeights.SemiBold,
			Color = UiValue.From(() => device()?.Level == DeviceLevel.Low ? LunaticPalette.Danger : normal),
			MaxLines = 1
		}, look, false);
	}

	private static UiWhen More(Func<BatteryFit> fit, BatteryWidgetLook look)
	{
		return new UiWhen
		{
			Key = "moreGate",
			Condition = () => fit().More > 0,
			Content = () => Styled(new UiTextRun
			{
				Key = "more",
				Text = UiText.Optional(() => Strings.More(fit().More.ToString(CultureInfo.InvariantCulture))),
				Size = Sz(_text, look),
				MinSize = Sz(_minText, look),
				Weight = UiComponentTextWeights.SemiBold,
				Color = UiValue.Of(LunaticPalette.InkMuted),
				MaxLines = 1
			}, look, false)
		};
	}

	private static UiWhen Message(UiState<BatteryWidgetState> state, BatteryWidgetLook look)
	{
		return new UiWhen
		{
			Key = "messageGate",
			Condition = () => state.Value.Devices.Count == 0,
			Content = () => Styled(new UiTextRun
			{
				Key = "message",
				Text = UiText.Optional(() => state.Value.IsOpen ? Strings.NoDevices() : Errors.NotOpen()),
				Size = Sz(_text, look),
				MinSize = Sz(_minText, look),
				Role = UiComponentTextRoles.Secondary,
				Align = UiComponentAlignments.Center,
				MaxLines = 3
			}, look)
		};
	}

	private static UiText Label(LunaticBatteryDevice? device)
	{
		if (device is null)
		{
			return UiText.None();
		}

		if (device.Percent is not { } value)
		{
			return Strings.DeviceLabelNoPercent(device.DisplayName);
		}

		var percent = value.ToString(CultureInfo.InvariantCulture);
		return device.Level switch
		{
			DeviceLevel.Charging => Strings.DeviceLabelCharging(device.DisplayName, percent),
			DeviceLevel.Low => Strings.DeviceLabelLow(device.DisplayName, percent),
			_ => Strings.DeviceLabel(device.DisplayName, percent)
		};
	}
}
