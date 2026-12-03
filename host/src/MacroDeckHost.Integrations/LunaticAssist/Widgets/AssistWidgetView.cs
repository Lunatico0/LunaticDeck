using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticShared;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Errors;
using Names = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// 1x1: avatar, badge and "Assist". 2x1 (and wider, one row): avatar, the last message in two lines and the
// first quick reply. 2x2 or larger: header, state in words, the last message and up to two quick replies.
// Nothing here animates (rule 8); the state is always a color plus a glyph on the avatar, and a word in the large layout (rule 9).
internal static class AssistWidgetView
{
	public const string Root = "assist";

	// How many characters of a quick reply fit per column of a large widget. Two replies sit side by side
	// only when each one fits 12 x columns; otherwise only the first one is shown.
	public const int ReplyCharsPerColumn = 12;

	// A large widget never shows more than two replies; 5 columns or more use the 4-column limit.
	public const int MaxReplies = 2;

	public const int MaxReplyColumns = 4;

	private static readonly UiLength _smallAvatar = UiLength.Capped(0.5, 64);
	private static readonly UiLength _avatar = UiLength.Capped(0.34, 44);
	private static readonly UiLength _headerAvatar = UiLength.Capped(0.22, 32);
	private static readonly UiLength _badge = UiLength.Capped(0.17, 20);
	private static readonly UiLength _dot = UiLength.Capped(0.07, 9);
	private static readonly UiSize _avatarIcon = UiSize.FromParent(0.8, 0.27);
	// The unanswered badge on the avatar is 40% of its diameter, whatever the avatar size; the count is 60% of the badge.
	private static readonly UiLength _avatarBadge = UiLength.OfParent(0.4, 0.2);
	private static readonly UiSize _avatarBadgeText = UiSize.FromParent(0.6, 0.1);
	private static readonly UiSize _headerBadgeText = UiSize.FromParent(0.6, 0.1);
	private static readonly UiLength _titleText = UiLength.Capped(0.12, 14);
	private static readonly UiLength _text = UiLength.Capped(0.1, 12);
	private static readonly UiLength _minText = UiLength.Capped(0.08, 10);
	private static readonly UiLength _gap = UiLength.Capped(0.04, 5);
	private static readonly UiLength _buttonPadding = UiLength.Capped(0.04, 5);
	private static readonly UiSize _stateIcon = UiSize.Capped(0.12, 14);
	private static readonly UiSize _ring =UiSize.Capped(3d / UiLength.Cell, 3);

	public static UiElement Build(
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		int cornerRadius = UiWidgetSafeArea.DefaultCornerRadius,
		UiState<UiResource?>? icon = null)
	{
		ArgumentNullException.ThrowIfNull(state);
		ArgumentNullException.ThrowIfNull(reply);

		var padding = UiWidgetSafeArea.For(cornerRadius);
		var iconState = icon ?? new UiState<UiResource?>(null);

		return new UiModifier
		{
			Key = Root,
			Opacity = UiValue.From(() => state.Value.IsOff ? LunaticPalette.OfflineOpacity : 1d),
			Child = new UiResponsive
			{
				Key = "layout",
				Default = Small(state, padding, iconState),
				Variants =
				[
					new UiResponsiveVariant
					{
						MinWidth = 3.5, MinHeight = 1.5, Content = Large("large4", state, reply, padding, 4, iconState)
					},
					new UiResponsiveVariant
					{
						MinWidth = 2.5, MinHeight = 1.5, Content = Large("large3", state, reply, padding, 3, iconState)
					},
					new UiResponsiveVariant
					{
						MinWidth = 1.5, MinHeight = 1.5, Content = Large("large2", state, reply, padding, 2, iconState)
					},
					new UiResponsiveVariant { MinWidth = 1.5, Content = Wide(state, reply, padding, iconState) }
				]
			}
		};
	}

	// The quick replies a large widget of this many columns shows: two when each fits, else the first.
	internal static IReadOnlyList<string> Replies(IReadOnlyList<string> suggestions, int columns)
	{
		ArgumentNullException.ThrowIfNull(suggestions);

		if (suggestions.Count == 0)
		{
			return [];
		}

		var limit = ReplyCharsPerColumn * Math.Min(columns, MaxReplyColumns);
		var pair = suggestions.Take(MaxReplies).ToList();
		return pair.Count == MaxReplies && pair.All(text => text.Length <= limit) ? pair : [suggestions[0]];
	}

	internal static string StateColor(AssistState state)
	{
		return state switch
		{
			AssistState.Waiting => LunaticPalette.Warning,
			AssistState.Thinking => LunaticPalette.Info,
			AssistState.Idle => LunaticPalette.Success,
			_ => LunaticPalette.InkMuted
		};
	}

	private static UiText StateWord(AssistWidgetState state)
	{
		return state.State switch
		{
			AssistState.Waiting => Strings.Waiting(),
			AssistState.Thinking => Strings.Thinking(),
			AssistState.Idle => Strings.Idle(),
			_ => Strings.Off()
		};
	}

	private static UiText Message(AssistWidgetState state)
	{
		if (state.IsOff)
		{
			return Errors.NotConnected();
		}

		if (state.State == AssistState.Idle)
		{
			return state.LastTime is { } time ? Strings.IdleSince(time) : Strings.IdleNoTime();
		}

		return UiText.Of(state.Summary ?? string.Empty);
	}

	// Quick replies only while it waits (07-lunatic-assist.md): answering something already answered clutters the chat.
	private static IReadOnlyList<string> Offered(AssistWidgetState state)
	{
		return state.State == AssistState.Waiting ? state.Suggestions : [];
	}

	private static UiStack Small(UiState<AssistWidgetState> state, UiSize padding, UiState<UiResource?> icon)
	{
		return new UiStack
		{
			Key = "small",
			Direction = UiComponentDirections.Vertical,
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Avatar(state, _smallAvatar, icon, true),
				new UiTextRun
				{
					Key = "name",
					Text = Strings.ShortName(),
					Size = _titleText,
					MinSize = _minText,
					Weight = UiComponentTextWeights.SemiBold,
					Role = UiComponentTextRoles.Primary,
					MaxLines = 1
				}
			]
		};
	}

	private static UiStack Wide(
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		UiState<UiResource?> icon)
	{
		return new UiStack
		{
			Key = "wide",
			Direction = UiComponentDirections.Horizontal,
			Align = UiComponentAlignments.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				Avatar(state, _avatar, icon, true),
				new UiStack
				{
					Key = "body",
					Direction = UiComponentDirections.Vertical,
					Justify = UiComponentJustify.Center,
					Gap = _gap,
					Fill = true,
					Children =
					[
						MessageText(state, 2),
						Replies("replies", state, reply, () => Offered(state.Value).Take(1).ToList())
					]
				}
			]
		};
	}

	private static UiStack Large(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		int columns,
		UiState<UiResource?> icon)
	{
		return new UiStack
		{
			Key = key,
			Direction = UiComponentDirections.Vertical,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				new UiStack
				{
					Key = "header",
					Direction = UiComponentDirections.Horizontal,
					Align = UiComponentAlignments.Center,
					Gap = _gap,
					Children =
					[
						Avatar(state, _headerAvatar, icon, false),
						new UiTextRun
						{
							Key = "title",
							Text = Names.Name(),
							Size = _titleText,
							MinSize = _minText,
							Weight = UiComponentTextWeights.SemiBold,
							Role = UiComponentTextRoles.Primary,
							MaxLines = 1,
							Fill = true
						},
						new UiWhen
						{
							Key = "badgeGate",
							Condition = () => state.Value.ShowsBadge,
							Content = () => Badge(state, _badge, _headerBadgeText)
						}
					]
				},
				new UiStack
				{
					Key = "status",
					Direction = UiComponentDirections.Horizontal,
					Align = UiComponentAlignments.Center,
					Gap = _gap,
					Children =
					[
						new UiModifier
						{
							Key = "dotFrame",
							Frame = new UiFrame { Width = _dot, Height = _dot },
							Child = new UiShape
							{
								Key = "dot",
								Shape = UiComponentShapes.Circle,
								Color = UiValue.From(() => StateColor(state.Value.State))
							}
						},
						new UiTextRun
						{
							Key = "state",
							Text = UiText.Optional(() => StateWord(state.Value)),
							Size = _text,
							MinSize = _minText,
							Role = UiComponentTextRoles.Secondary,
							MaxLines = 1,
							Fill = true
						}
					]
				},
				MessageText(state, 3) with { Fill = true },
				Replies("replies", state, reply, () => Replies(Offered(state.Value), columns))
			]
		};
	}

	private static UiTextRun MessageText(UiState<AssistWidgetState> state, int maxLines)
	{
		return new UiTextRun
		{
			Key = "message",
			Text = UiText.Optional(() => Message(state.Value)),
			Size = _text,
			MinSize = _minText,
			Role = UiComponentTextRoles.Primary,
			MaxLines = maxLines
		};
	}

	private static UiStack Replies(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		Func<IReadOnlyList<string>> offered)
	{
		return new UiStack
		{
			Key = key,
			Direction = UiComponentDirections.Horizontal,
			Gap = _gap,
			Children =
			[
				.. Enumerable.Range(0, MaxReplies).Select(slot => new UiWhen
				{
					Key = $"reply{slot}Gate",
					Condition = () => offered().Count > slot,
					Content = () => ReplyButton(slot, reply, offered)
				})
			]
		};
	}

	private static UiButton ReplyButton(int slot, Func<string, UiEventOutcome> reply, Func<IReadOnlyList<string>> offered)
	{
		return new UiButton
		{
			Key = $"reply{slot}",
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = _buttonPadding,
			Fill = true,
			Events =
			[
				UiEventHandler.On(UiComponentEvents.Press, _ => offered() is { } replies && replies.Count > slot
					? reply(replies[slot])
					: UiEventOutcome.Rejected("This quick reply is no longer offered."))
			],
			Children =
			[
				new UiTextRun
				{
					Key = "label",
					Text = UiText.From(() => offered().ElementAtOrDefault(slot) ?? string.Empty),
					Size = _text,
					MinSize = _minText,
					Weight = UiComponentTextWeights.SemiBold,
					Align = UiComponentAlignments.Center,
					MaxLines = 1
				}
			]
		};
	}

	// The round Lunatic Assist icon with a ring in the state color. In the small layouts the unanswered count sits on
	// red at its top right; from 2x2 the count moves to the header row instead. No icon resolved: the ring stays empty.
	private static UiModifier Avatar(
		UiState<AssistWidgetState> state,
		UiLength size,
		UiState<UiResource?> icon,
		bool showsBadge)
	{
		List<UiElement> layers =
		[
			new UiShape
			{
				Key = "ring",
				Shape = UiComponentShapes.Circle,
				Color = UiValue.Of(LunaticPalette.SurfaceRaised),
				StrokeColor = UiValue.From(() => StateColor(state.Value.State)),
				StrokeWidth = _ring
			},
			new UiStack
			{
				Key = "iconBox",
				Align = UiComponentAlignments.Center,
				Justify = UiComponentJustify.Center,
				Children =
				[
					new UiWhen
					{
						Key = "iconGate",
						Condition = () => icon.Value is not null,
						Content = () => new UiImage
						{
							Key = "avatarIcon",
							Source = UiValue.Optional(() => icon.Value is { } resource ? resource : UiValue.None<UiResource>()),
							Size = _avatarIcon,
							MainSize = _avatarIcon
						}
					}
				]
			},
			new UiStack
			{
				Key = "stateCorner",
				Direction = UiComponentDirections.Horizontal,
				Justify = UiComponentJustify.End,
				Align = UiComponentAlignments.End,
				Children = [StateMark(state)]
			}
		];

		if (showsBadge)
		{
			layers.Add(new UiStack
			{
				Key = "badgeCorner",
				Direction = UiComponentDirections.Horizontal,
				Justify = UiComponentJustify.End,
				Align = UiComponentAlignments.Start,
				Children =
				[
					new UiWhen
					{
						Key = "badgeGate",
						Condition = () => state.Value.ShowsBadge,
						Content = () => Badge(state, _avatarBadge, _avatarBadgeText)
					}
				]
			});
		}

		return new UiModifier
		{
			Key = "avatar",
			Frame = new UiFrame { Width = size, Height = size },
			AccessibilityLabel = UiText.Optional(() => StateWord(state.Value)),
			Child = new UiLayer { Key = "avatarLayer", Children = [.. layers] }
		};
	}

	// Rule 9: a glyph per state at the avatar's bottom right, so the state reads without its color in 1x1 and 2x1,
	// where the state word is not drawn. All are ui.icon version 1 glyphs.
	internal static string StateIcon(AssistState state)
	{
		return state switch
		{
			AssistState.Waiting => UiIcons.MessageSquare,
			AssistState.Thinking => UiIcons.DotsVertical,
			AssistState.Idle => UiIcons.Check,
			_ => UiIcons.Power
		};
	}

	private static UiModifier StateMark(UiState<AssistWidgetState> state)
	{
		return new UiModifier
		{
			Key = "stateMark",
			Frame = new UiFrame { Width = _badge, Height = _badge },
			Child = new UiLayer
			{
				Key = "stateMarkLayer",
				Children =
				[
					new UiShape
					{
						Key = "stateMarkDot",
						Shape = UiComponentShapes.Circle,
						Color = UiValue.Of(LunaticPalette.SurfaceRaised)
					},
					new UiStack
					{
						Key = "stateMarkIcon",
						Align = UiComponentAlignments.Center,
						Justify = UiComponentJustify.Center,
						Children =
						[
							new UiIcon
							{
								Key = "stateIcon",
								Icon = UiValue.From(() => StateIcon(state.Value.State)),
								Size = _stateIcon,
								Color = UiValue.From(() => StateColor(state.Value.State))
							}
						]
					}
				]
			}
		};
	}

	private static UiModifier Badge(UiState<AssistWidgetState> state, UiLength size, UiSize textSize)
	{
		return new UiModifier
		{
			Key = "badge",
			Frame = new UiFrame { Width = size, Height = size },
			Child = new UiLayer
			{
				Key = "badgeLayer",
				Children =
				[
					new UiShape
					{
						Key = "badgeDot",
						Shape = UiComponentShapes.Circle,
						Color = UiValue.Of(LunaticPalette.Danger)
					},
					new UiStack
					{
						Key = "badgeCount",
						Align = UiComponentAlignments.Center,
						Justify = UiComponentJustify.Center,
						Children =
						[
							new UiTextRun
							{
								Key = "count",
								Text = UiText.From(() => state.Value.Unanswered.ToString(CultureInfo.InvariantCulture)),
								Size = textSize,
								Align = UiComponentAlignments.Center,
								Weight = UiComponentTextWeights.Bold,
								Color = UiValue.Of(LunaticPalette.OnDanger),
								MaxLines = 1
							}
						]
					}
				]
			}
		};
	}
}
