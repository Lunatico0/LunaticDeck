using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.LunaticDesign;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// The three other styles of the widget (see BatteryWidgetStyle). Sizes are in reference pixels (Fixed), so a
// style can say "30 px" the way the spec does; the Appearance "Size (%)" grows base and cap together.
// Low is never only a color: the red percent (or bar, or ring) always comes with the localized word "Low".
internal static partial class BatteryWidgetView
{
	// A: the percent is the main element, the name sits below it. Two columns.
	private const double BigPercentPx = 36;
	private const double BigPercentMinPx = 16;
	private const double BigCellPx = 100;
	// The name is as legible as the text of the Assist widget (its 16 px), clipped to one line.
	private const double BigNamePx = 16;
	private const double BigNameMinPx = 12;

	// B: name and percent on one line, the bar below.
	private const double ListTextPx = 14;
	private const double ListTextMinPx = 10;
	private const double BarPx = 6;
	// The column of the percent: room for "100%" (4 characters of semibold digits) at ListTextPx, so a long name
	// gives way and never the number.
	private const double ListPercentColumnPx = 44;

	// Name, low word and title of every style.
	private const double SmallTextPx = 12;
	private const double SmallTextMinPx = 9;
	private const double GlyphPx = 14;

	private static UiLength Fixed(double px)
	{
		return UiLength.Capped(px / UiLength.Cell, px);
	}

	private static UiSize FixedSize(double px)
	{
		return UiSize.Capped(px / UiLength.Cell, px);
	}

	// What a layout with room for `capacity` places draws. The bar list can put the lowest charge first.
	private static Func<BatteryFit> Fitter(UiState<BatteryWidgetState> state, int capacity, bool lowestFirst)
	{
		return () =>
		{
			var fit = state.Value.FitFor(capacity);
			return lowestFirst ? new BatteryFit(BatteryWidgetLayout.ByLowest(fit.Shown), fit.More) : fit;
		};
	}

	private static IEnumerable<UiElement> Title(BatteryWidgetLook look)
	{
		if (look.Label is not { } label)
		{
			return [];
		}

		return
		[
			Styled(new UiTextRun
			{
				Key = "title",
				Text = UiText.Of(label),
				Size = Sz(Fixed(SmallTextPx), look),
				MinSize = Sz(Fixed(SmallTextMinPx), look),
				Role = UiComponentTextRoles.Secondary,
				Weight = UiComponentTextWeights.SemiBold,
				Align = UiComponentAlignments.Center,
				MaxLines = 1
			}, look)
		];
	}

	private static UiTextRun Name(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look, double px = SmallTextPx, bool useLabel = false)
	{
		return Styled(new UiTextRun
		{
			Key = $"p{index}name",
			Text = useLabel && look.Label is { } label
				? UiText.Of(label)
				: UiText.Optional(() => device() is { } shown ? UiText.Of(shown.DisplayName) : UiText.None()),
			Size = Sz(Fixed(px), look),
			MinSize = Sz(Fixed(SmallTextMinPx), look),
			Role = UiComponentTextRoles.Secondary,
			Align = UiComponentAlignments.Center,
			MaxLines = 1
		}, look);
	}

	private static UiWhen LowWord(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look, double px = SmallTextPx)
	{
		return new UiWhen
		{
			Key = $"p{index}lowGate",
			Condition = () => device()?.Level == DeviceLevel.Low,
			Content = () => Styled(new UiTextRun
			{
				Key = $"p{index}low",
				Text = UiText.Of(Strings.LowWord()),
				Size = Sz(Fixed(px), look),
				MinSize = Sz(Fixed(SmallTextMinPx), look),
				Weight = UiComponentTextWeights.SemiBold,
				Align = UiComponentAlignments.Center,
				Color = UiValue.Of(LunaticPalette.Danger),
				MaxLines = 1
			}, look, false)
		};
	}

	// The device glyph in its own frame (an icon alone takes the stack's whole height), then the bolt while charging.
	private static UiElement[] Glyphs(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look)
	{
		return
		[
			new UiModifier
			{
				Key = $"p{index}kindFrame",
				Frame = new UiFrame { Width = Fixed(GlyphPx + 2), Height = Fixed(GlyphPx + 2) },
				Child = KindIcon(index, device, FixedSize(GlyphPx), look)
			},
			new UiWhen
			{
				Key = $"p{index}boltGate",
				Condition = () => device()?.Level == DeviceLevel.Charging,
				Content = () => new UiModifier
				{
					Key = $"p{index}boltFrame",
					Frame = new UiFrame { Width = Fixed(GlyphPx + 2), Height = Fixed(GlyphPx + 2) },
					Child = new UiIcon
					{
						Key = $"p{index}bolt",
						Icon = UiIcons.Zap,
						Size = FixedSize(GlyphPx),
						Color = UiValue.Of(LunaticPalette.Info)
					}
				}
			}
		];
	}

	// ---- A: big numbers -----------------------------------------------------------------------------------------

	private static UiResponsive BigNumbers(UiState<BatteryWidgetState> state, UiSize padding, BatteryWidgetLook look)
	{
		return new UiResponsive
		{
			Key = "layout",
			Default = BigGrid("big4", state, padding, BatteryWidgetState.SmallCapacity, look),
			Variants =
			[
				new UiResponsiveVariant
				{
					MinHeight = LargeExtent,
					Content = BigGrid("big6", state, padding, BatteryWidgetState.LargeCapacity, look)
				}
			]
		};
	}

	private static UiStack BigGrid(string key, UiState<BatteryWidgetState> state, UiSize padding, int capacity, BatteryWidgetLook look)
	{
		var fit = Fitter(state, capacity, false);

		return new UiStack
		{
			Key = key,
			Direction = UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Message(state, look),
				.. Title(look),
				new UiStack
				{
					Key = "bigGrid",
					Direction = UiComponentDirections.Vertical,
					Align = UiComponentAlignments.Center,
					Justify = UiComponentJustify.Center,
					Gap = _gap,
					Children = [.. Enumerable.Range(0, capacity / 2).Select(row => BigRow(row, fit, look))]
				},
				More(fit, look)
			]
		};
	}

	private static UiWhen BigRow(int row, Func<BatteryFit> fit, BatteryWidgetLook look)
	{
		return new UiWhen
		{
			Key = $"bigRow{row}Gate",
			Condition = () => fit().Shown.Count > row * 2,
			Content = () => new UiStack
			{
				Key = $"bigRow{row}",
				Direction = UiComponentDirections.Horizontal,
				Align = UiComponentAlignments.Center,
				Justify = UiComponentJustify.Center,
				Gap = _gap,
				Children = [BigSlot(row * 2, fit, look), BigSlot(row * 2 + 1, fit, look), BigPad(row * 2 + 1, fit)]
			}
		};
	}

	// One column of the grid.
	private static UiWhen BigSlot(int index, Func<BatteryFit> fit, BatteryWidgetLook look)
	{
		LunaticBatteryDevice? Device() => fit().Shown.ElementAtOrDefault(index);

		return new UiWhen
		{
			Key = $"p{index}Gate",
			Condition = () => fit().Shown.Count > index,
			Content = () => new UiModifier
			{
				Key = $"p{index}frame",
				Frame = new UiFrame { Width = Fixed(BigCellPx) },
				AccessibilityLabel = UiText.Optional(() => Label(Device())),
				Child = BigCell(index, Device, look)
			}
		};
	}

	// An empty place of the width of a column, so a lone device stays in the first column.
	private static UiWhen BigPad(int index, Func<BatteryFit> fit)
	{
		return new UiWhen
		{
			Key = $"p{index}PadGate",
			Condition = () => fit().Shown.Count <= index,
			Content = () => new UiModifier
			{
				Key = $"p{index}pad",
				Frame = new UiFrame { Width = Fixed(BigCellPx) },
				Child = new UiStack { Key = $"p{index}padStack", Children = [] }
			}
		};
	}

	private static UiTextRun BigName(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look)
	{
		return Name(index, device, look, BigNamePx) with { MinSize = Sz(Fixed(BigNameMinPx), look) };
	}

	private static UiStack BigCell(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look)
	{
		return new UiStack
		{
			Key = $"p{index}",
			Direction = UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Children =
			[
				Percent(index, device, Fixed(BigPercentPx), Fixed(BigPercentMinPx), look, look.AccentColor ?? look.Ink),
				new UiStack
				{
					Key = $"p{index}meta",
					Direction = UiComponentDirections.Horizontal,
					Align = UiComponentAlignments.Center,
					Justify = UiComponentJustify.Center,
					Gap = _gap,
					Children =
					[
						.. Glyphs(index, device, look),
						.. look.ShowName ? [BigName(index, device, look)] : Array.Empty<UiElement>()
					]
				},
				LowWord(index, device, look)
			]
		};
	}

	// ---- B: bar list --------------------------------------------------------------------------------------------

	private static UiResponsive BarList(UiState<BatteryWidgetState> state, UiSize padding, BatteryWidgetLook look)
	{
		return new UiResponsive
		{
			Key = "layout",
			Default = BarRows("list4", state, padding, BatteryWidgetState.SmallCapacity, look),
			Variants =
			[
				new UiResponsiveVariant
				{
					MinHeight = LargeExtent,
					Content = BarRows("list6", state, padding, BatteryWidgetState.LargeCapacity, look)
				}
			]
		};
	}

	private static UiStack BarRows(string key, UiState<BatteryWidgetState> state, UiSize padding, int capacity, BatteryWidgetLook look)
	{
		var fit = Fitter(state, capacity, look.Sort == BatteryWidgetSort.Lowest);

		return new UiStack
		{
			Key = key,
			Direction = UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Stretch,
			Justify = UiComponentJustify.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Message(state, look),
				.. Title(look),
				.. Enumerable.Range(0, capacity).Select(index => BarRow(index, fit, look)),
				More(fit, look)
			]
		};
	}

	private static UiWhen BarRow(int index, Func<BatteryFit> fit, BatteryWidgetLook look)
	{
		LunaticBatteryDevice? Device() => fit().Shown.ElementAtOrDefault(index);

		return new UiWhen
		{
			Key = $"p{index}Gate",
			Condition = () => fit().Shown.Count > index,
			Content = () => new UiModifier
			{
				Key = $"p{index}row",
				AccessibilityLabel = UiText.Optional(() => Label(Device())),
				Child = new UiStack
				{
					Key = $"p{index}",
					Direction = UiComponentDirections.Vertical,
					Align = UiComponentAlignments.Stretch,
					Gap = UiLength.Capped(2 / UiLength.Cell, 2),
					Children =
					[
						new UiStack
						{
							Key = $"p{index}head",
							Direction = UiComponentDirections.Horizontal,
							Align = UiComponentAlignments.Center,
							Justify = UiComponentJustify.SpaceBetween,
							Gap = _gap,
							Children =
							[
								new UiStack
								{
									Key = $"p{index}who",
									Direction = UiComponentDirections.Horizontal,
									Align = UiComponentAlignments.Center,
									Gap = _gap,
									Fill = true,
									Children =
									[
										.. Glyphs(index, Device, look),
										ListName(index, Device, look)
									]
								},
								new UiStack
								{
									Key = $"p{index}what",
									Direction = UiComponentDirections.Horizontal,
									Align = UiComponentAlignments.Center,
									Gap = _gap,
									Children =
									[
										LowWord(index, Device, look, ListTextPx),
										new UiModifier
										{
											Key = $"p{index}percentColumn",
											Frame = new UiFrame { Width = Sz(Fixed(ListPercentColumnPx), look) },
											Child = Percent(index, Device, Fixed(ListTextPx), Fixed(ListTextMinPx), look) with
											{
												Align = UiComponentAlignments.End
											}
										}
									]
								}
							]
						},
						new UiModifier
						{
							Key = $"p{index}barFrame",
							Frame = new UiFrame { Height = Fixed(BarPx) },
							Child = Bar(index, Device, look)
						}
					]
				}
			}
		};
	}

	// The name of a row reads like the percent beside it: the same size, left aligned.
	private static UiTextRun ListName(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look)
	{
		return Name(index, device, look, ListTextPx) with
		{
			MinSize = Sz(Fixed(ListTextMinPx), look),
			Align = UiComponentAlignments.Start
		};
	}

	private static UiRangeBar Bar(int index, Func<LunaticBatteryDevice?> device, BatteryWidgetLook look)
	{
		return new UiRangeBar
		{
			Key = $"p{index}bar",
			Thickness = FixedSize(BarPx),
			Start = 0d,
			End = UiValue.From(() => device()?.Percent is { } percent ? Math.Clamp(percent / 100d, 0d, 1d) : 0d),
			StartColor = UiValue.From(() => LitColor(device()?.Level ?? DeviceLevel.Unknown, look)),
			EndColor = UiValue.From(() => LitColor(device()?.Level ?? DeviceLevel.Unknown, look))
		};
	}

	// ---- C: single ring -----------------------------------------------------------------------------------------

	// The ring and the number grow with the cell: one tier per size of tile, as the spec lists them.
	private sealed record RingTier(double Ring, double Number, double Name);

	private static UiResponsive SingleRing(UiState<BatteryWidgetState> state, UiSize padding, BatteryWidgetLook look)
	{
		return new UiResponsive
		{
			Key = "layout",
			Default = RingTile("ring1", state, padding, new RingTier(64, 20, 12), look),
			Variants =
			[
				new UiResponsiveVariant
				{
					MinWidth = 3,
					MinHeight = 3,
					Content = RingTile("ring3", state, padding, new RingTier(144, 40, 16), look)
				},
				new UiResponsiveVariant
				{
					MinWidth = 2,
					MinHeight = 2,
					Content = RingTile("ring2", state, padding, new RingTier(96, 28, 14), look)
				}
			]
		};
	}

	// The same proportions as the 1x1 ring of the current style, scaled to `ring` pixels.
	private static RingSize RingOf(double ring)
	{
		var factor = ring / 64;
		return new RingSize(
			Fixed(ring), FixedSize(4 * factor), FixedSize(12 * factor), Fixed(12 * factor), Fixed(ring + 8 * factor), FixedSize(20 * factor));
	}

	private static UiStack RingTile(string key, UiState<BatteryWidgetState> state, UiSize padding, RingTier tier, BatteryWidgetLook look)
	{
		LunaticBatteryDevice? Device() => state.Value.Primary;

		return new UiStack
		{
			Key = key,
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
						Children =
						[
							RingBox(0, Device, RingOf(tier.Ring), look),
							Percent(0, Device, Fixed(tier.Number), Fixed(tier.Number * 0.6), look),
							Name(0, Device, look, tier.Name, true),
							LowWord(0, Device, look, tier.Name)
						]
					}
				}
			]
		};
	}
}
