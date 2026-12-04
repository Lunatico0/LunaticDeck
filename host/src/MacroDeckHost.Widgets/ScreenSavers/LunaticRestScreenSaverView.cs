using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.References;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Localization;
using MacroDeckHost.LunaticDesign;
using MacroDeckHost.Widgets.Battery;
using MacroDeckHost.Widgets.Clock;

namespace MacroDeckHost.Widgets.ScreenSavers;

/// <summary>What the rest screen shows besides the clock: how many Assist messages wait for an answer and
/// the devices whose battery it lists.</summary>
internal sealed record LunaticRestViewState
{
	public static readonly LunaticRestViewState Empty = new();

	public int Unanswered { get; init; }

	public IReadOnlyList<BatteryFace> Faces { get; init; } = [];

	public bool Equals(LunaticRestViewState? other)
	{
		return other is not null && Unanswered == other.Unanswered && Faces.SequenceEqual(other.Faces);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Unanswered, Faces.Count);
	}
}

/// <summary>The rest screen of the deck (lunatic/design/screens/telefono/R4Reposo): Assist's unanswered messages
/// on top, the time and date in the middle, the device batteries and the way back at the bottom. Nothing in it
/// moves.</summary>
internal static class LunaticRestScreenSaverView
{
	private const int IconVersion = 2;

	// The same format negotiation the clock widget uses: a reader that predates a pinned format draws the
	// reader's own one.
	private const int PinnedFormatVersion = 2;

	// The big time is drawn a little dimmer than the date and the rest (R4Reposo.html).
	private const double ClockOpacity = 0.82;

	private static readonly UiLength _markSize = UiLength.Capped(0.07, 24);
	private static readonly UiSize _markRing = UiSize.Capped(0.008, 2);
	private static readonly UiSize _markIcon = UiSize.Capped(0.033, 14);
	private static readonly UiSize _topText = UiSize.Capped(0.045, 14);
	private static readonly UiSize _topGap = UiSize.Capped(0.02, 8);
	private static readonly UiLength _ringSize = UiLength.Capped(0.08, 28);
	private static readonly UiSize _glyphSize = UiSize.Capped(0.04, 16);
	private static readonly UiSize _percentText = UiSize.Capped(0.04, 13);
	private static readonly UiSize _deviceGap = UiSize.Capped(0.015, 6);
	private static readonly UiSize _groupGap = UiSize.Capped(0.04, 18);
	private static readonly UiSize _timeText = UiSize.FromBasis(0.24);
	private static readonly UiSize _timeMinText = UiSize.FromBasis(0.13);
	private static readonly UiSize _dateText = UiSize.FromBasis(0.08);
	private static readonly UiSize _noticeText = UiSize.FromBasis(0.08);
	private static readonly UiSize _noticeMinText = UiSize.FromBasis(0.06);
	private static readonly UiSize _clockGap = UiSize.FromBasis(0.03);

	public static UiElement Build(ClockScreenSaverData config, UiState<LunaticRestViewState> state)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(state);

		return new UiStack
		{
			Key = "screensaver",
			Fill = true,
			Direction = UiComponentDirections.Vertical,
			Justify = UiComponentJustify.SpaceBetween,
			Align = UiComponentAlignments.Stretch,
			Padding = 0.06,
			Children =
			[
				Top(state),
				Clock(config.ToClock()),
				Bottom(state)
			]
		};
	}

	private static UiStack Top(UiState<LunaticRestViewState> state)
	{
		return new UiStack
		{
			Key = "assist",
			Direction = UiComponentDirections.Horizontal,
			Justify = UiComponentJustify.End,
			Align = UiComponentAlignments.Center,
			Children =
			[
				new UiWhen
				{
					Key = "unansweredGate",
					Condition = () => state.Value.Unanswered > 0,
					Content = () => new UiStack
					{
						Key = "unanswered",
						Direction = UiComponentDirections.Horizontal,
						Align = UiComponentAlignments.Center,
						Gap = _topGap,
						Children =
						[
							Mark(),
							new UiTextRun
							{
								Key = "unansweredText",
								Text = UiText.FromLocalized(()
									=> AppStrings.ScreenSavers.LunaticRest.Unanswered(state.Value.Unanswered)),
								Size = _topText,
								Color = UiValue.Of(LunaticPalette.InkMuted),
								MaxLines = 1
							}
						]
					}
				}
			]
		};
	}

	// Own clock nodes instead of ClockWidgetView: the time here is semibold and a little faded and the date
	// is muted, while the standalone clock screensaver keeps its own look.
	private static UiStack Clock(ClockWidgetData config)
	{
		var reference = UiValue.Of(UiTimeReference.InZone(config.TimeZone));
		var children = new List<UiElement>
		{
			new UiModifier
			{
				Key = "timeFade",
				Opacity = UiValue.Of(ClockOpacity),
				Child = DigitalTime(config, reference)
			}
		};

		if (config.ShowDate)
		{
			children.Add(Date(reference));
		}

		return new UiStack
		{
			Key = "clock",
			Direction = UiComponentDirections.Vertical,
			Justify = UiComponentJustify.Center,
			Align = UiComponentAlignments.Start,
			Gap = _clockGap,
			Children = children
		};
	}

	private static UiDynamicText DigitalTime(ClockWidgetData config, UiValue<UiTimeReference> reference)
	{
		var pinned = TimeFormat(config);
		var plain = TimeRun(config,
			reference,
			pinned is null ? "time" : "timeLocalized",
			UiTimeFormats.Time,
			UpdateRequired());

		return pinned is null
			? plain
			: TimeRun(config, reference, "time", pinned, plain) with { RequiredComponentVersion = PinnedFormatVersion };
	}

	private static UiDynamicText TimeRun(
		ClockWidgetData config,
		UiValue<UiTimeReference> reference,
		string key,
		string format,
		UiElement fallback)
	{
		return new UiDynamicText
		{
			Key = key,
			Value = reference,
			Format = format,
			Seconds = config.ShowSeconds,
			Size = _timeText,
			MinSize = _timeMinText,
			Weight = UiComponentTextWeights.SemiBold,
			Color = UiValue.Of(LunaticPalette.Ink),
			Align = UiComponentAlignments.Start,
			Fallback = fallback
		};
	}

	private static UiDynamicText Date(UiValue<UiTimeReference> reference)
	{
		var plain = DateRun(reference, "dateLocalized", UiTimeFormats.Date);

		return DateRun(reference, "date", UiTimeFormats.DateLong, plain) with
		{
			RequiredComponentVersion = PinnedFormatVersion
		};
	}

	private static UiDynamicText DateRun(
		UiValue<UiTimeReference> reference,
		string key,
		string format,
		UiElement? fallback = null)
	{
		return new UiDynamicText
		{
			Key = key,
			Value = reference,
			Format = format,
			Size = _dateText,
			Weight = UiComponentTextWeights.Regular,
			Color = UiValue.Of(LunaticPalette.InkMuted),
			Align = UiComponentAlignments.Start,
			Fallback = fallback ?? new UiTextRun { Key = "dateFallback", Text = UiText.Of(string.Empty) }
		};
	}

	private static string? TimeFormat(ClockWidgetData config)
	{
		return config.HourCycle switch
		{
			ClockHourCycle.TwelveHour => config.LeadingZero
				? UiTimeFormats.Time12HourPadded
				: UiTimeFormats.Time12Hour,
			ClockHourCycle.TwentyFourHour => config.LeadingZero
				? UiTimeFormats.Time24Hour
				: UiTimeFormats.Time24HourUnpadded,
			_ => null
		};
	}

	private static UiTextRun UpdateRequired()
	{
		return new UiTextRun
		{
			Key = "timeFallback",
			Text = UiText.FromLocalized(AppStrings.Widgets.Clock.UpdateRequired),
			Size = _noticeText,
			MinSize = _noticeMinText,
			Color = UiValue.Of(LunaticPalette.InkMuted),
			MaxLines = 3
		};
	}

	// The Assist mark: a teal disc with a chat icon and, because only messages that wait for an answer show it, the
	// amber "waiting" ring. Its own icon lives in the Assist integration, which this project cannot reach.
	// A layer takes no size of its own: it needs a modifier frame, or its children fill the whole screen.
	private static UiModifier Mark()
	{
		return new UiModifier
		{
			Key = "assistSized",
			Frame = new UiFrame { Width = _markSize, Height = _markSize },
			Child = MarkLayer()
		};
	}

	private static UiLayer MarkLayer()
	{
		return new UiLayer
		{
			Key = "assistMark",
			Children =
			[
				new UiShape
				{
					Key = "assistFill",
					Shape = UiComponentShapes.Circle,
					Color = UiValue.Of(LunaticPalette.Brand)
				},
				new UiShape
				{
					Key = "assistRing",
					Shape = UiComponentShapes.Circle,
					StrokeColor = LunaticPalette.Warning,
					StrokeWidth = _markRing
				},
				new UiStack
				{
					Key = "assistCentre",
					Direction = UiComponentDirections.Horizontal,
					Justify = UiComponentJustify.Center,
					Align = UiComponentAlignments.Center,
					Children =
					[
						new UiIcon
						{
							Key = "assistIcon",
							Icon = UiIcons.MessageSquare,
							Size = _markIcon,
							MainSize = _markIcon,
							Color = UiValue.Of(LunaticPalette.OnBrand)
						}
					]
				}
			]
		};
	}

	private static UiStack Bottom(UiState<LunaticRestViewState> state)
	{
		return new UiStack
		{
			Key = "bottom",
			Direction = UiComponentDirections.Horizontal,
			Justify = UiComponentJustify.Start,
			Align = UiComponentAlignments.Center,
			Children =
			[
				new UiWhen
				{
					Key = "batteriesGate",
					Condition = () => state.Value.Faces.Count > 0,
					Content = () => new UiStack
					{
						Key = "batteries",
						Direction = UiComponentDirections.Horizontal,
						Align = UiComponentAlignments.Center,
						Gap = _groupGap,
						Children =
						[
							new UiRepeat<BatteryFace>
							{
								Key = "devices",
								Items = UiValue.From(() => state.Value.Faces),
								KeySelector = Identity,
								Template = (face, _) => Device(face, PositionOf(state, face))
							}
						]
					}
				}
			]
		};
	}

	// The node id needs a position: a device id carries characters a node id cannot.
	private static int PositionOf(UiState<LunaticRestViewState> state, BatteryFace face)
	{
		var faces = state.Value.Faces;
		for (var i = 0; i < faces.Count; i++)
		{
			if (faces[i].Id == face.Id)
			{
				return i;
			}
		}

		return 0;
	}

	// A device is rebuilt whenever anything it shows changes, so its key carries all of that.
	private static string Identity(BatteryFace face)
	{
		return string.Join('|',
			face.Id,
			face.Level?.ToString(CultureInfo.InvariantCulture),
			face.Kind,
			face.Status,
			face.ChargeState);
	}

	private static UiStack Device(BatteryFace face, int position)
	{
		var level = LevelOf(face);
		var percent = BatteryWidgetView.PercentOf(face);
		var text = face.Level is not null && face.Status != BatteryFaceStatus.NotAvailable
			? percent + "%"
			: percent;

		return new UiStack
		{
			Key = $"device-{position.ToString(CultureInfo.InvariantCulture)}",
			Direction = UiComponentDirections.Horizontal,
			Align = UiComponentAlignments.Center,
			Gap = _deviceGap,
			Children =
			[
				new UiModifier
				{
					Key = "dialSized",
					Frame = new UiFrame { Width = _ringSize, Height = _ringSize },
					Child = new UiLayer
					{
						Key = "dial",
						Children = [.. Segments(face, level), Centre(face)]
					}
				},
				new UiTextRun
				{
					Key = "percent",
					Text = text,
					Spans = UiValue.Of<IReadOnlyList<UiTextSpan>>([new UiTextSpan { Text = text, Monospace = true }]),
					Size = _percentText,
					Color = UiValue.Of(level == LunaticRingLevel.Low ? LunaticPalette.Danger : LunaticPalette.InkMuted)
				}
			]
		};
	}

	// A device with no reading, or one that is not connected, is not judged: its ring is the muted one.
	private static LunaticRingLevel LevelOf(BatteryFace face)
	{
		return face.IsMuted ? LunaticRingLevel.Unknown : LunaticRing.LevelOf(face.Level, face.IsCharging);
	}

	// The deck battery widget's ring: 8 segments, the lit ones in the level color, the rest in the edge color.
	private static IEnumerable<UiShape> Segments(BatteryFace face, LunaticRingLevel level)
	{
		var lit = face.Level is { } value && face.Status != BatteryFaceStatus.NotAvailable
			? LunaticRing.LitSegments(value)
			: 0;
		var color = LunaticRing.ColorOf(level);

		return Enumerable.Range(0, LunaticRing.Segments).Select(segment => new UiShape
		{
			Key = $"seg{segment.ToString(CultureInfo.InvariantCulture)}",
			Shape = UiComponentShapes.Path,
			Path = UiValue.Of(LunaticRing.SegmentPath(segment)),
			Color = UiValue.Of(segment < lit ? color : LunaticPalette.ControlEdge)
		});
	}

	private static UiStack Centre(BatteryFace face)
	{
		var color = UiValue.Of(face.IsMuted ? LunaticPalette.InkMuted : LunaticPalette.Ink);

		return new UiStack
		{
			Key = "centre",
			Direction = UiComponentDirections.Horizontal,
			Justify = UiComponentJustify.Center,
			Align = UiComponentAlignments.Center,
			Children =
			[
				new UiIcon
				{
					Key = "glyph",
					Icon = BatteryWidgetView.IconOf(face.Kind),
					Size = _glyphSize,
					MainSize = _glyphSize,
					Color = color,
					RequiredComponentVersion = IconVersion,
					Fallback = new UiIcon
					{
						Key = "glyphFallback",
						Icon = BatteryWidgetView.FallbackIconOf(face.Kind),
						Size = _glyphSize,
						MainSize = _glyphSize,
						Color = color
					}
				}
			]
		};
	}
}
