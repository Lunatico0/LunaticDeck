using System.Globalization;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.References;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Components;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Domain.Widgets;

namespace MacroDeckHost.Widgets.ActionButton;

/// <summary>
/// Builds the Action Button's fixed tree: the button node and its label text node are always both
/// present, and every state-dependent value is a lazy closure over <paramref name="activeState" /> - see
/// <see cref="Build" />. This is what turns a state flip into two <c>set-properties</c> patches instead
/// of a structural reconcile.
/// </summary>
internal static class ActionButtonWidgetView
{
	// The retired ActionButtonWidgetComponent's fixed 5px label inset, expressed as a basis fraction
	// (issue's resolved decision: "the 5 px label padding becomes a 0.05 basis fraction").
	private const double LabelPadding = 0.05;
	private const double BaseLabelBoxPadding = 0.03;
	private const double LabelBoxRadius = 0.03;

	// The Display preset's value text is a fixed large size, well above the 0.14 default label, and its
	// progress bar a fixed thin track. The percentage becomes a position out of 100 * DisplayProgressScale ms.
	private const double DisplayValueSize = 0.32;
	private const double DisplayBarThickness = 0.08;
	private const double DisplayPadding = 0.06;
	private const long DisplayProgressScale = 1000;

	public static UiElement Build(
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState,
		UiState<string?> labelText,
		UiState<IReadOnlyList<string?>> extraLabelTexts,
		UiState<IReadOnlyDictionary<WidgetIconReference, UiResource>> iconResources,
		UiState<WidgetIconResolution> iconProvider,
		UiResource? imageResource,
		IReadOnlyList<UiEventHandler> events,
		int cornerRadius = WidgetSafeArea.DefaultCornerRadius,
		ActionButtonKeyStatus? keyStatus = null,
		ActionButtonDisplayState? display = null,
		UiState<IReadOnlySet<WidgetIconReference>>? vectorIcons = null)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(activeState);
		ArgumentNullException.ThrowIfNull(labelText);
		ArgumentNullException.ThrowIfNull(extraLabelTexts);
		ArgumentNullException.ThrowIfNull(iconResources);
		ArgumentNullException.ThrowIfNull(iconProvider);
		ArgumentNullException.ThrowIfNull(events);

		var (label, labelRow) = LabelChain(string.Empty,
			() => Appearance(config, activeState).PrimaryLabel,
			() => labelText.Value,
			false);

		var labelLayer = new UiLayer
		{
			Key = "labels",
			Fill = UiValue.Of(true),
			Children =
			[
				LabelSlot("Primary", () => Appearance(config, activeState).PrimaryLabel, () => labelText.Value),
				new UiRepeat<int>
				{
					Key = "extraLabels",
					Items = UiValue.From(() =>
						(IReadOnlyList<int>)Enumerable.Range(0, config.Value.ExtraLabelSlots).ToList()),
					KeySelector = slot => slot.ToString(CultureInfo.InvariantCulture),
					Template = (slot, _) => ExtraLabelSlot(slot, config, activeState, extraLabelTexts)
				}
			],
			Fallback = labelRow
		};

		bool Overlay()
		{
			return display is not null
				&& config.Value.DisplayMode is ActionButtonDisplayModes.Value or ActionButtonDisplayModes.Progress;
		}

		var button = new UiButton
		{
			Key = "actionButton",
			Padding = WidgetSafeArea.For(cornerRadius),
			Justify = UiValue.From(() => JustifyFor(Appearance(config, activeState).LabelPosition)),
			Background = UiValue.Optional(() =>
			{
				var background = Appearance(config, activeState).BackgroundColor;

				return background is null ? UiValue.None<string>() : UiValue.Of(background);
			}),
			Source = UiValue.Optional(() =>
				Backdrop(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons).Source),
			Fit = UiValue.Optional(()
				=> BackdropDisplay(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons) is
					{ Fit: ActionButtonIconDisplay.Cover }
					? UiValue.Of(ActionButtonIconDisplay.Cover)
					: UiValue.None<string>()),
			Zoom = UiValue.Optional(() =>
				BackdropDisplay(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons) is { } d
				&& d.Zoom != 100
					? UiValue.Of(d.Zoom / 100.0)
					: UiValue.None<double>()),
			OffsetX = UiValue.Optional(() =>
				BackdropDisplay(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons) is { } d
				&& d.OffsetX != 0
					? UiValue.Of(d.OffsetX / 100.0)
					: UiValue.None<double>()),
			OffsetY = UiValue.Optional(() =>
				BackdropDisplay(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons) is { } d
				&& d.OffsetY != 0
					? UiValue.Of(d.OffsetY / 100.0)
					: UiValue.None<double>()),
			Opacity = UiValue.Optional(() =>
				BackdropDisplay(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons) is { } d
				&& d.Opacity != 100
					? UiValue.Of(d.Opacity / 100.0)
					: UiValue.None<double>()),
			Tint = UiValue.Optional(() =>
				Backdrop(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons).Tint is { } tint
					? UiValue.Of(tint)
					: UiValue.None<string>()),
			BorderStyle = UiValue.Optional(() =>
			{
				var style = Appearance(config, activeState).Border?.Style;

				return style is null ? UiValue.None<string>() : UiValue.Of(style);
			}),
			BorderColor = UiValue.Optional(() =>
			{
				var color = Appearance(config, activeState).Border?.Color;

				return color is null ? UiValue.None<string>() : UiValue.Of(color);
			}),
			// Live only: the tone comes from the provider's current state definition and busy from the run
			// registry, so neither is ever saved. The saved colors stay, for readers that ignore both.
			Tone = keyStatus is null
				? default
				: UiValue.Optional(() =>
					keyStatus.Tones.Value.TryGetValue(activeState.Value ?? string.Empty, out var tone)
						? UiValue.Of(tone)
						: UiValue.None<string>()),
			Busy = keyStatus is null ? default : UiValue.From(() => keyStatus.Running.Value),
			Events = events,
			Children =
			[
				new UiWhen
				{
					Key = "labels-flat",
					Condition = () => !config.Value.UsesLabelLayer && !Overlay(),
					Content = () => labelRow
				},
				new UiWhen
				{
					Key = "labels-layered",
					Condition = () => config.Value.UsesLabelLayer && !Overlay(),
					Content = () => labelLayer
				},
				// Display preset, value and progress modes: the value sits under the same labels, which use
				// the layered form here so each label keeps its own position over it.
				new UiWhen
				{
					Key = "display",
					Condition = Overlay,
					Content = () => DisplayOverlay(config, activeState, display!, labelLayer)
				}
			],
			Fallback = new UiStack
			{
				Key = "actionButtonFallback",
				Padding = UiSize.FromBasis(LabelPadding),
				Justify = UiValue.From(() => JustifyFor(Appearance(config, activeState).LabelPosition)),
				Background = UiValue.Optional(() =>
				{
					var background = Appearance(config, activeState).BackgroundColor;

					return background is null ? UiValue.None<string>() : UiValue.Of(background);
				}),
				Children = [label]
			}
		};

		if (keyStatus is null)
		{
			return button;
		}

		// Merges into the button's own node as modifiers.disabled, which also strips its events while the
		// key's integration is off or its provider reports it unavailable.
		return new UiModifier
		{
			Key = "actionButtonStatus",
			Disabled = UiValue.From(() => keyStatus.Unavailable.Value),
			Child = button
		};
	}

	/// <summary>The Display preset's value and progress modes. The value is large centered text; progress is a
	/// bar along the bottom edge that reuses <c>macrodeck.progress-bar</c> with a halted reference whose position
	/// is the percentage. The labels come after, so they draw on top.</summary>
	private static UiLayer DisplayOverlay(
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState,
		ActionButtonDisplayState display,
		UiLayer labelLayer)
	{
		return new UiLayer
		{
			// Short on purpose: node ids are capped at 128 characters and the primary label sits deep below this.
			Key = "dv",
			Fill = UiValue.Of(true),
			Children =
			[
				new UiStack
				{
					Key = "displayStack",
					Direction = UiComponentDirections.Vertical,
					Padding = UiSize.FromBasis(DisplayPadding),
					Justify = UiValue.From(() => config.Value.DisplayMode == ActionButtonDisplayModes.Progress
						? UiComponentJustify.End
						: UiComponentJustify.Center),
					Children =
					[
						new UiWhen
						{
							Key = "displayValueGate",
							Condition = () => config.Value.DisplayMode == ActionButtonDisplayModes.Value
								&& !string.IsNullOrEmpty(display.Text.Value),
							Content = () => new UiTextRun
							{
								Key = "displayValue",
								Text = UiText.From(() => display.Text.Value ?? string.Empty),
								Size = UiSize.FromBasis(DisplayValueSize),
								Align = UiComponentAlignments.Center,
								Color = UiValue.From(() => Appearance(config, activeState).PrimaryLabel.Color),
								FontFace = UiValue.Optional(() =>
									Appearance(config, activeState).PrimaryLabel.FontFace is { } face
										? UiValue.Of(face)
										: UiValue.None<string>()),
								Wrap = UiValue.Of(true)
							}
						},
						new UiWhen
						{
							Key = "displayProgressGate",
							Condition = () => config.Value.DisplayMode == ActionButtonDisplayModes.Progress,
							Content = () => new UiProgressBar
							{
								Key = "displayProgress",
								MainSize = DisplayBarThickness,
								Thickness = DisplayBarThickness,
								Value = UiValue.From(() => UiProgressReference.Halted(
									(long)Math.Round(ActionButtonDisplayState.ParsePercent(display.Text.Value)
										* DisplayProgressScale),
									DateTimeOffset.UnixEpoch,
									100 * DisplayProgressScale))
							}
						}
					]
				},
				labelLayer
			]
		};
	}

	private static UiTransform ExtraLabelSlot(
		int slot,
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState,
		UiState<IReadOnlyList<string?>> extraLabelTexts)
	{
		return LabelSlot(slot.ToString(CultureInfo.InvariantCulture), Resolved, Text);

		ActionButtonResolvedLabel Resolved()
		{
			var labels = Appearance(config, activeState).ExtraLabels;

			return slot < labels.Count ? labels[slot] : ActionButtonResolvedLabel.Empty;
		}

		string? Text()
		{
			var texts = extraLabelTexts.Value;

			return slot < texts.Count ? texts[slot] : null;
		}
	}

	// The outer transform moves the slot by a fraction of the content box and the pin inside the row moves
	// the label back by the same fraction of its own size, so 0 is flush start and 1 is flush end.
	private static UiTransform LabelSlot(string suffix, Func<ActionButtonResolvedLabel> resolved, Func<string?> text)
	{
		var (_, row) = LabelChain(suffix, resolved, text, true);

		return new UiTransform
		{
			Key = $"labelSlot{suffix}",
			OffsetX = Fraction(() => resolved().X / 100.0),
			OffsetY = Fraction(() => resolved().Y / 100.0),
			Children =
			[
				new UiStack
				{
					Key = $"labelAnchor{suffix}",
					Justify = UiValue.Of(UiComponentJustify.Start),
					Children = [row]
				}
			]
		};
	}

	private static UiValue<double> Fraction(Func<double> fraction)
	{
		return UiValue.Optional(()
			=> fraction() is var value && value != 0 ? UiValue.Of(value) : UiValue.None<double>());
	}

	private static (UiTextRun Label, UiStack Row) LabelChain(
		string suffix,
		Func<ActionButtonResolvedLabel> resolved,
		Func<string?> text,
		bool placed)
	{
		var label = new UiTextRun
		{
			Key = $"label{suffix}",
			// The resolved text, never the raw stored label: a template must never reach the wire
			// unrendered. The session patches it from its own label signal handling.
			Text = UiText.Optional(() => text() is { } value ? UiText.Of(value) : UiText.None()),
			Size = UiSize.From(() => UiLength.OfBasis(resolved().FontSizePercent / 100.0)),
			Align = UiValue.From(() => AlignFor(resolved().TextAlign)),
			Color = UiValue.From(() => resolved().Color),
			FontFace = UiValue.Optional(() =>
			{
				var face = resolved().FontFace;

				return face is null ? UiValue.None<string>() : UiValue.Of(face);
			}),
			Wrap = UiValue.Of(true),
			Shadow = UiValue.Optional(() => resolved().Shadow ? UiValue.None<bool>() : UiValue.Of(false)),
			StrokeColor = UiValue.Optional(() =>
				resolved() is { HasOutline: true } outlined
					? UiValue.Of(outlined.OutlineColor!)
					: UiValue.None<string>()),
			StrokeWidth = UiSize.Optional(() =>
				resolved() is { HasOutline: true } outlined
					? UiSize.FromBasis(outlined.OutlineWidth / 100.0)
					: UiSize.None())
		};

		var labelBox = new UiModifier
		{
			Key = $"labelBox{suffix}",
			Padding = UiSize.From(() => UiLength.OfBasis(LabelBoxPadding(resolved()))),
			Background = UiValue.Optional(() =>
				resolved().BoxColor is { } color
					? UiValue.Of(UiBackground.Solid(color))
					: UiValue.None<UiBackground>()),
			Radius = UiSize.From(() => UiLength.OfBasis(resolved().HasBox ? LabelBoxRadius : 0)),
			BorderWidth = UiSize.Optional(() =>
				resolved() is { HasBoxBorder: true } bordered
					? UiSize.FromBasis(bordered.BoxBorderWidth / 100.0)
					: UiSize.None()),
			BorderColor = UiValue.Optional(() =>
				resolved() is { HasBoxBorder: true } bordered
					? UiValue.Of(bordered.BoxBorderColor!)
					: UiValue.None<string>()),
			Fill = placed
				? default
				: UiValue.Optional(() => resolved().HasBox ? UiValue.None<bool>() : UiValue.Of(true)),
			Child = label
		};

		var labelRow = new UiStack
		{
			Key = $"labelRow{suffix}",
			Direction = UiComponentDirections.Horizontal,
			Justify = placed
				? UiValue.Of(UiComponentJustify.Start)
				: UiValue.Optional(() =>
					resolved() is { HasBox: true } boxed
						? UiValue.Of(JustifyForAlign(boxed.TextAlign))
						: UiValue.None<string>()),
			Children =
			[
				placed
					? new UiTransform
					{
						Key = $"labelPin{suffix}",
						OffsetX = Fraction(() => -resolved().X / 100.0),
						OffsetY = Fraction(() => -resolved().Y / 100.0),
						Children = [labelBox]
					}
					: labelBox
			]
		};

		return (label, labelRow);
	}

	// The modifier border is drawn inside the box edge, so the padding grows with it to keep it off the text.
	private static double LabelBoxPadding(ActionButtonResolvedLabel label)
	{
		if (!label.HasBox)
		{
			return 0;
		}

		return BaseLabelBoxPadding + (label.HasBoxBorder ? label.BoxBorderWidth / 100.0 : 0);
	}

	private static ActionButtonResolvedAppearance Appearance(
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState)
	{
		return config.Value.Resolve(activeState.Value);
	}

	private readonly record struct ResolvedBackdrop(
		UiValue<UiResource> Source,
		ActionButtonIconDisplay? Display,
		string? Tint = null);

	/// <summary>
	/// An active icon provider (issue #425) takes precedence over the configured icon entirely - the same
	/// image for every state, never falling back to the legacy imageUrl face either, since the provider
	/// answered rather than left the question open. Framing (<see cref="ActionButtonIconDisplay" />) still
	/// comes from the state's own configured <c>iconDisplay</c> regardless of which source supplies the
	/// image: the provider owns which image, the widget owns how it is drawn.
	/// </summary>
	private static ResolvedBackdrop Backdrop(
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState,
		UiState<IReadOnlyDictionary<WidgetIconReference, UiResource>> iconResources,
		UiState<WidgetIconResolution> iconProvider,
		UiResource? imageResource,
		ActionButtonDisplayState? displayState,
		UiState<IReadOnlySet<WidgetIconReference>>? vectorIcons)
	{
		// A Display button in image mode draws its local file as the key background. A path that is not a
		// valid image leaves the image cell empty and falls through to whatever the button drew before.
		if (displayState is not null
			&& config.Value.DisplayMode == ActionButtonDisplayModes.Image
			&& displayState.Image.Value is { } displayImage)
		{
			return new ResolvedBackdrop(UiValue.Of(displayImage),
				new ActionButtonIconDisplay { Fit = ActionButtonIconDisplay.Cover });
		}

		var icon = config.Value.ResolveIcon(activeState.Value);
		var display = icon?.Display;

		if (iconProvider.Value.IsActive)
		{
			return iconProvider.Value.Resource is { } providerResource
				? new ResolvedBackdrop(UiValue.Of(providerResource), display)
				: new ResolvedBackdrop(UiValue.None<UiResource>(), display);
		}

		if (icon is not null && iconResources.Value.TryGetValue(icon.Icon, out var iconResource))
		{
			var isVector = vectorIcons?.Value.Contains(icon.Icon) ?? false;

			return new ResolvedBackdrop(UiValue.Of(iconResource),
				display,
				config.Value.IconTint(activeState.Value, icon, isVector));
		}

		// The legacy imageUrl face is drawn only as a last resort, when no icon resolves at all - never
		// as a substitute for an icon this session simply failed to fetch bytes for.
		if (icon is null && imageResource is not null)
		{
			return new ResolvedBackdrop(UiValue.Of(imageResource), null);
		}

		return new ResolvedBackdrop(UiValue.None<UiResource>(), null);
	}

	private static ActionButtonIconDisplay? BackdropDisplay(
		UiState<ActionButtonWidgetData> config,
		UiState<string?> activeState,
		UiState<IReadOnlyDictionary<WidgetIconReference, UiResource>> iconResources,
		UiState<WidgetIconResolution> iconProvider,
		UiResource? imageResource,
		ActionButtonDisplayState? display,
		UiState<IReadOnlySet<WidgetIconReference>>? vectorIcons)
	{
		return Backdrop(config, activeState, iconResources, iconProvider, imageResource, display, vectorIcons).Display;
	}

	private static string JustifyFor(string labelPosition)
	{
		return labelPosition switch
		{
			"top" => UiComponentJustify.Start,
			"bottom" => UiComponentJustify.End,
			_ => UiComponentJustify.Center
		};
	}

	private static string JustifyForAlign(string textAlign)
	{
		return textAlign switch
		{
			"left" => UiComponentJustify.Start,
			"right" => UiComponentJustify.End,
			_ => UiComponentJustify.Center
		};
	}

	private static string AlignFor(string textAlign)
	{
		return textAlign switch
		{
			"left" => UiComponentAlignments.Start,
			"right" => UiComponentAlignments.End,
			_ => UiComponentAlignments.Center
		};
	}
}
