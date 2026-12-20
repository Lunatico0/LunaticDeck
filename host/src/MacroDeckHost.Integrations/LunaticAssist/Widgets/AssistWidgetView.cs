using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Protocol;
using MacroDeckHost.LunaticDesign;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Errors;
using Names = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// 1x1: avatar, badge and "Assist". 2x1 (and wider, one row): avatar, the last message in two lines and the
// first quick reply. 2x2 or larger: header, state in words, the last message and up to two quick replies.
// The "Texto grande" and "Se ajusta solo" styles redraw the 2x2 and larger layouts and lift the small ones to a
// legible 16 px; "Actual" is the layout above, untouched.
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

	// The pixel sizes the new styles ask for, in reference pixels (see UiLength.Cell).
	private const double _legibleTextPx = 16;
	private const double _largeMessagePx = 20;
	private const double _largeStateWordPx = 14;
	private const double _largeHeaderAvatarPx = 24;
	private const double _largeHeaderMarkPx = 12;
	private const double _autoFitMaxPx = 32;
	private const double _buttonHeightPx = 40;
	private const double _buttonMinTextPx = 12;

	// Only a fallback: the message asks for as many lines as its box has room for (FillLines), and a client that does
	// not know that bounds it by this instead.
	private const int _messageBackupLines = 8;

	// A quick reply wraps to two lines before it is clipped.
	private const int ReplyMaxLines = 2;

	private static readonly UiLength _smallAvatar = UiLength.Capped(0.5, 64);
	private static readonly UiLength _avatar = UiLength.Capped(0.34, 44);
	private static readonly UiLength _headerAvatar = UiLength.Capped(0.22, 32);
	private static readonly UiLength _badge = UiLength.Capped(0.17, 20);
	// The unanswered dot of a small or wide widget in the new styles: it must hold a 16 px count.
	private static readonly UiLength _legibleBadge = UiLength.Capped(0.2, 24);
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
	// The position dots: the one on is bigger than the rest (and teal), so it reads without its color (rule 9).
	private static readonly UiLength _dotOn = Fixed(8);
	private static readonly UiLength _dotOff = Fixed(5);
	private static readonly UiLength _dotGap = Fixed(4);
	private static readonly UiSize _ring =UiSize.Capped(3d / UiLength.Cell, 3);

	public static UiElement Build(
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		int cornerRadius = UiWidgetSafeArea.DefaultCornerRadius,
		UiState<UiResource?>? icon = null,
		AssistWidgetLook? look = null,
		Func<int, UiEventOutcome>? move = null)
	{
		ArgumentNullException.ThrowIfNull(state);
		ArgumentNullException.ThrowIfNull(reply);

		var padding = UiWidgetSafeArea.For(cornerRadius);
		var iconState = icon ?? new UiState<UiResource?>(null);
		var style = look ?? AssistWidgetLook.Default;

		UiElement layout = new UiResponsive
		{
			Key = "layout",
			Default = Small(state, padding, iconState, style),
			Variants =
			[
				new UiResponsiveVariant
				{
					MinWidth = 3.5, MinHeight = 1.5, Content = Swipeable("large4Swipe", Large("large4", state, reply, padding, 4, iconState, style), move)
				},
				new UiResponsiveVariant
				{
					MinWidth = 2.5, MinHeight = 1.5, Content = Swipeable("large3Swipe", Large("large3", state, reply, padding, 3, iconState, style), move)
				},
				new UiResponsiveVariant
				{
					MinWidth = 1.5, MinHeight = 1.5, Content = Swipeable("large2Swipe", Large("large2", state, reply, padding, 2, iconState, style), move)
				},
				new UiResponsiveVariant { MinWidth = 1.5, Content = Swipeable("wideSwipe", Wide(state, reply, padding, iconState, style), move) }
			]
		};

		// A layer draws its children over the whole tile, so the paint sits behind the layout and the layout still
		// picks its variant by the tile's size.
		return new UiModifier
		{
			Key = Root,
			Opacity = UiValue.From(() => state.Value.IsOff ? LunaticPalette.OfflineOpacity : 1d),
			Child = style.BackgroundColor is { } background
				? new UiLayer
				{
					Key = "assistTile",
					Children =
					[
						new UiStack { Key = "assistBackground", Fill = true, Background = UiValue.Of(background) },
						layout
					]
				}
				: layout
		};
	}

	// A flick across the tile pages between the last messages: left goes to an older one, right back. Only the sizes
	// that show a message listen: a node that listens to a gesture owns the pointer, and the 1x1 must keep the tile's
	// own click action (go to a folder, run something).
	private static UiElement Swipeable(string key, UiElement content, Func<int, UiEventOutcome>? move)
	{
		return move is null
			? content
			: new UiModifier
			{
				Key = key,
				Events = [UiEventHandler.On(UiComponentEvents.Swipe, data => Swiped(data, move))],
				Child = content
			};
	}

	private static UiEventOutcome Swiped(UiEventData data, Func<int, UiEventOutcome> move)
	{
		if (!data.TryGetString(out var direction))
		{
			return UiEventOutcome.Rejected("A swipe carries its direction.");
		}

		return direction switch
		{
			"left" => move(1),
			"right" => move(-1),
			_ => UiEventOutcome.Accepted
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

	// A length that stays the same number of reference pixels, so a style can say "20 px" the way the spec does.
	private static UiLength Fixed(double px)
	{
		return UiLength.Capped(px / UiLength.Cell, px);
	}

	// A text size of the style, grown or shrunk by the Appearance "Size (%)".
	private static UiLength Sz(UiLength length, AssistWidgetLook look)
	{
		return LunaticWidgetText.Scale(length, look.FontScale);
	}

	// The user's face for every run, and the user's color (or the ink that reads on their background) where the
	// run carries the widget's own words. Counts and reply labels keep their palette color: they sit on a badge
	// and on a button face, not on the tile.
	private static UiTextRun Styled(UiTextRun run, AssistWidgetLook look, bool ink = true)
	{
		var styled = look.FontFaceId is { } face ? run with { FontFace = UiValue.Of(face) } : run;
		return ink && look.Ink is { } color ? styled with { Color = UiValue.Of(color) } : styled;
	}

	private static UiText Named(AssistWidgetLook look, UiText fallback)
	{
		return look.Label is { } label ? UiText.Of(label) : fallback;
	}

	// The text beside the icon: the Appearance label wins, then the conversation title, then the style's own text.
	private static UiText Heading(UiState<AssistWidgetState> state, AssistWidgetLook look, Func<UiText> fallback)
	{
		return look.Label is { } label
			? UiText.Of(label)
			: UiText.Optional(() => state.Value.Title is { } title ? UiText.Of(title) : fallback());
	}

	// Bold for a conversation title; the text it replaces keeps the weight it had.
	private static UiValue<string> HeadingWeight(UiState<AssistWidgetState> state, AssistWidgetLook look, string plain)
	{
		return look.Label is not null
			? UiValue.Of(plain)
			: UiValue.From(() => state.Value.Title is null ? plain : UiComponentTextWeights.Bold);
	}

	private static bool Legible(AssistWidgetLook look)
	{
		return look.Style != AssistWidgetStyle.Current;
	}

	private static UiStack Small(
		UiState<AssistWidgetState> state,
		UiSize padding,
		UiState<UiResource?> icon,
		AssistWidgetLook look)
	{
		var legible = Legible(look);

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
				legible
					? Avatar(state, _smallAvatar, icon, true, look, new AvatarMarks { Badge = _legibleBadge, BadgeText = Fixed(_legibleTextPx) })
					: Avatar(state, _smallAvatar, icon, true, look),
				Styled(new UiTextRun
				{
					Key = "name",
					Text = Named(look, Strings.ShortName()),
					Size = Sz(legible ? Fixed(_legibleTextPx) : _titleText, look),
					MinSize = Sz(legible ? Fixed(_legibleTextPx) : _minText, look),
					Weight = UiComponentTextWeights.SemiBold,
					Role = UiComponentTextRoles.Primary,
					MaxLines = 1
				}, look)
			]
		};
	}

	private static UiStack Wide(
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		UiState<UiResource?> icon,
		AssistWidgetLook look)
	{
		var legible = Legible(look);
		var text = legible ? Fixed(_legibleTextPx) : _text;
		var minText = legible ? Fixed(_legibleTextPx) : _minText;

		return new UiStack
		{
			Key = "wide",
			Direction = UiComponentDirections.Horizontal,
			Align = UiComponentAlignments.Center,
			Padding = padding,
			Gap = _gap,
			Children =
			[
				legible
					? Avatar(state, _avatar, icon, true, look, new AvatarMarks { Badge = _legibleBadge, BadgeText = Fixed(_legibleTextPx) })
					: Avatar(state, _avatar, icon, true, look),
				new UiStack
				{
					Key = "body",
					Direction = UiComponentDirections.Vertical,
					Justify = UiComponentJustify.Center,
					Gap = _gap,
					Fill = true,
					Children =
					[
						Middle(MessageText(state, look, text, minText), UiComponentJustify.Center),
						Position(state),
						Replies("replies", state, reply, () => Offered(state.Value).Take(1).ToList(), look, text, minText)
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
		UiState<UiResource?> icon,
		AssistWidgetLook look)
	{
		return look.Style switch
		{
			AssistWidgetStyle.LargeText => LargeText(key, state, reply, padding, icon, look),
			AssistWidgetStyle.AutoFit => AutoFit(key, state, reply, padding, icon, look),
			_ => Current(key, state, reply, padding, columns, icon, look)
		};
	}

	private static UiStack Current(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		int columns,
		UiState<UiResource?> icon,
		AssistWidgetLook look)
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
						Avatar(state, _headerAvatar, icon, false, look),
						Styled(new UiTextRun
						{
							Key = "title",
							Text = Heading(state, look, () => Names.Name()),
							Size = Sz(_titleText, look),
							MinSize = Sz(_minText, look),
							Weight = HeadingWeight(state, look, UiComponentTextWeights.SemiBold),
							Role = UiComponentTextRoles.Primary,
							MaxLines = 1,
							Fill = true
						}, look),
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
						Styled(new UiTextRun
						{
							Key = "state",
							Text = UiText.Optional(() => StateWord(state.Value)),
							Size = Sz(_text, look),
							MinSize = Sz(_minText, look),
							Role = UiComponentTextRoles.Secondary,
							MaxLines = 1,
							Fill = true
						}, look)
					]
				},
				Middle(MessageText(state, look, _text, _minText)),
				Position(state),
				Replies("replies", state, reply, () => Replies(Offered(state.Value), columns), look, _text, _minText)
			]
		};
	}

	// "Texto grande": a small header (avatar, state word, badge), the message at 20 px in up to three lines, and
	// two 40 px replies, with a "..." button when the assistant offered more than two.
	private static UiStack LargeText(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		UiState<UiResource?> icon,
		AssistWidgetLook look)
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
						Avatar(state, Fixed(_largeHeaderAvatarPx), icon, false, look,
							new AvatarMarks { Mark = Fixed(_largeHeaderMarkPx), MarkIcon = UiSize.Capped(0.06, 8) }),
						Styled(new UiTextRun
						{
							Key = "state",
							Text = Heading(state, look, () => StateWord(state.Value)),
							Size = Sz(Fixed(_largeStateWordPx), look),
							Weight = HeadingWeight(state, look, UiComponentTextWeights.SemiBold),
							Role = UiComponentTextRoles.Primary,
							MaxLines = 1,
							Fill = true
						}, look),
						new UiWhen
						{
							Key = "badgeGate",
							Condition = () => state.Value.ShowsBadge,
							Content = () => Badge(state, _badge, _headerBadgeText)
						}
					]
				},
				Middle(MessageText(state, look, Fixed(_largeMessagePx), Fixed(_legibleTextPx))),
				Position(state),
				Replies("replies", state, reply, () => Offered(state.Value), look, Fixed(_legibleTextPx), Fixed(_buttonMinTextPx),
					tall: true, more: true)
			]
		};
	}

	// "Se ajusta solo": only the question, as large as the box allows (32 px down to 16), under the avatar with its
	// badge on top, and up to two 40 px replies. The state is the ring and the glyph of the avatar, no word.
	private static UiStack AutoFit(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		UiSize padding,
		UiState<UiResource?> icon,
		AssistWidgetLook look)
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
					Key = "top",
					Direction = UiComponentDirections.Horizontal,
					Align = UiComponentAlignments.Center,
					Gap = _gap,
					Children =
					[
						Avatar(state, _avatar, icon, true, look),
						new UiWhen
						{
							Key = "titleGate",
							Condition = () => look.Label is not null || state.Value.Title is not null,
							Content = () => Styled(new UiTextRun
							{
								Key = "title",
								Text = Heading(state, look, () => UiText.Of(string.Empty)),
								Size = Sz(_titleText, look),
								MinSize = Sz(_minText, look),
								Weight = UiComponentTextWeights.Bold,
								Role = UiComponentTextRoles.Primary,
								MaxLines = 1,
								Fill = true
							}, look)
						}
					]
				},
				Middle(Styled(new UiTextRun
				{
					Key = "message",
					Text = UiText.Optional(() => Message(state.Value)),
					Size = Sz(Fixed(_autoFitMaxPx), look),
					MinSize = Sz(Fixed(_legibleTextPx), look),
					Role = UiComponentTextRoles.Primary,
					Wrap = true,
					MaxLines = _messageBackupLines,
					FillLines = true
				}, look)),
				Position(state),
				Replies("replies", state, reply, () => Offered(state.Value), look, Fixed(_legibleTextPx), Fixed(_buttonMinTextPx),
					tall: true, more: false)
			]
		};
	}

	// The web client sizes a text by its width only, so a Fill on a text never makes it taller and the rows below stay
	// glued to it. A stack does take the height it is given: the message goes inside one that fills the free space
	// between the header and the replies, which pushes the replies to the bottom edge of the tile.
	private static UiStack Middle(UiElement message, string? justify = null)
	{
		return new UiStack
		{
			Key = "middle",
			Direction = UiComponentDirections.Vertical,
			Justify = justify is null ? default : UiValue.Of(justify),
			Fill = true,
			Children = [message]
		};
	}

	// One dot per message, the visible one bigger, centered between the message and the replies. Nothing is drawn
	// for a single message. The row has a fixed height so it never pushes the text or the replies when it appears.
	private static UiWhen Position(UiState<AssistWidgetState> state)
	{
		return new UiWhen
		{
			Key = "positionGate",
			Condition = () => state.Value.ShowsPosition,
			Content = () => new UiModifier
			{
				Key = "position",
				Frame = new UiFrame { Height = _dotOn },
				AccessibilityLabel = UiText.Optional(() => Strings.MessagePosition(
					(state.Value.Index + 1).ToString(CultureInfo.InvariantCulture),
					state.Value.Count.ToString(CultureInfo.InvariantCulture))),
				Child = new UiStack
				{
					Key = "positionDots",
					Direction = UiComponentDirections.Horizontal,
					Align = UiComponentAlignments.Center,
					Justify = UiComponentJustify.Center,
					Gap = _dotGap,
					Children =
					[
						.. Enumerable.Range(0, AssistProtocol.MaxRecent).SelectMany(slot => new UiElement[]
						{
							new UiWhen
							{
								Key = $"dot{slot}OnGate",
								Condition = () => state.Value.Count > slot && state.Value.Index == slot,
								Content = () => PositionDot($"dot{slot}On", _dotOn, LunaticPalette.Brand)
							},
							new UiWhen
							{
								Key = $"dot{slot}OffGate",
								Condition = () => state.Value.Count > slot && state.Value.Index != slot,
								Content = () => PositionDot($"dot{slot}Off", _dotOff, LunaticPalette.InkMuted)
							}
						})
					]
				}
			}
		};
	}

	private static UiModifier PositionDot(string key, UiLength size, string color)
	{
		return new UiModifier
		{
			Key = $"{key}Frame",
			Frame = new UiFrame { Width = size, Height = size },
			Child = new UiShape { Key = key, Shape = UiComponentShapes.Circle, Color = UiValue.Of(color) }
		};
	}

	private static UiTextRun MessageText(
		UiState<AssistWidgetState> state,
		AssistWidgetLook look,
		UiLength size,
		UiLength minSize)
	{
		return Styled(new UiTextRun
		{
			Key = "message",
			Text = UiText.Optional(() => Message(state.Value)),
			Size = Sz(size, look),
			MinSize = Sz(minSize, look),
			Role = UiComponentTextRoles.Primary,
			Wrap = true,
			MaxLines = _messageBackupLines,
			FillLines = true
		}, look);
	}

	private static UiStack Replies(
		string key,
		UiState<AssistWidgetState> state,
		Func<string, UiEventOutcome> reply,
		Func<IReadOnlyList<string>> offered,
		AssistWidgetLook look,
		UiLength textSize,
		UiLength minTextSize,
		bool tall = false,
		bool more = false)
	{
		ArgumentNullException.ThrowIfNull(state);

		List<UiElement> children =
		[
			.. Enumerable.Range(0, MaxReplies).Select(slot => (UiElement)new UiWhen
			{
				Key = $"reply{slot}Gate",
				Condition = () => offered().Count > slot,
				Content = () => Pill($"reply{slot}", ReplyButton(slot, reply, offered, look, textSize, minTextSize), look)
			})
		];

		if (more)
		{
			children.Add(new UiWhen
			{
				Key = "moreGate",
				Condition = () => offered().Count > MaxReplies,
				Content = () => Pill("more", MoreButton(look, textSize, minTextSize), look)
			});
		}

		return new UiStack
		{
			Key = key,
			Direction = UiComponentDirections.Horizontal,
			Gap = _gap,
			Children = [.. children]
		};
	}

	// The label has no shadow: the web client gives every text inside a button a blurred dark one so it reads over
	// artwork, and on a flat fill it only smudges the glyphs.
	// The reply as a pill: a capsule in the user's fill (the palette's pill fill by default) behind a transparent
	// button, so the touch, the focus and the press feedback stay the button's. A capsule rounds by half its own smaller side, so no radius is needed, but it also
	// fills whatever box it is given: the box has a FIXED height (40 px, scaled with the text size), never a fill, or
	// the capsule would stretch over the free space of a tall tile. Long labels shrink to their minimum size and then
	// clip at two lines.
	private static UiModifier Pill(string key, UiButton button, AssistWidgetLook look)
	{
		return new UiModifier
		{
			Key = $"{key}Box",
			Fill = true,
			Frame = new UiFrame { Height = Sz(Fixed(_buttonHeightPx), look) },
			Child = new UiLayer
			{
				Key = $"{key}Layer",
				Children =
				[
					new UiShape
					{
						Key = $"{key}Pill",
						Shape = UiComponentShapes.Capsule,
						Color = UiValue.Of(look.PillFillColor)
					},
					button
				]
			}
		};
	}

	private static UiButton ReplyButton(
		int slot,
		Func<string, UiEventOutcome> reply,
		Func<IReadOnlyList<string>> offered,
		AssistWidgetLook look,
		UiLength textSize,
		UiLength minTextSize)
	{
		return new UiButton
		{
			Key = $"reply{slot}",
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = _buttonPadding,
			Background = "transparent",
			Events =
			[
				UiEventHandler.On(UiComponentEvents.Press, _ => offered() is { } replies && replies.Count > slot
					? reply(replies[slot])
					: UiEventOutcome.Rejected("This quick reply is no longer offered."))
			],
			Children =
			[
				Styled(new UiTextRun
				{
					Key = "label",
					Text = UiText.From(() => offered().ElementAtOrDefault(slot) ?? string.Empty),
					Size = Sz(textSize, look),
					MinSize = Sz(minTextSize, look),
					Weight = UiComponentTextWeights.SemiBold,
					Align = UiComponentAlignments.Center,
					Color = look.PillInkColor,
					Shadow = false,
					Wrap = true,
					MaxLines = ReplyMaxLines
				}, look, ink: false)
			]
		};
	}

	// Opens nothing yet: the spec fixes the button, not what it does.
	private static UiButton MoreButton(AssistWidgetLook look, UiLength textSize, UiLength minTextSize)
	{
		return new UiButton
		{
			Key = "more",
			Align = UiComponentAlignments.Center,
			Justify = UiComponentJustify.Center,
			Padding = _buttonPadding,
			Background = "transparent",
			Children =
			[
				Styled(new UiTextRun
				{
					Key = "label",
					Text = Strings.MoreReplies(),
					Size = Sz(textSize, look),
					MinSize = Sz(minTextSize, look),
					Weight = UiComponentTextWeights.SemiBold,
					Align = UiComponentAlignments.Center,
					Color = look.PillInkColor,
					Shadow = false,
					Wrap = true,
					MaxLines = ReplyMaxLines
				}, look, ink: false)
			]
		};
	}

	// Sizes a style can change on the avatar: the unanswered badge and its count, and the state glyph.
	private sealed record AvatarMarks
	{
		public UiLength? Badge { get; init; }

		public UiSize? BadgeText { get; init; }

		public UiLength? Mark { get; init; }

		public UiSize? MarkIcon { get; init; }
	}

	// The round Lunatic Assist icon with a ring in the state color. In the small layouts the unanswered count sits on
	// red at its top right; from 2x2 the count moves to the header row instead. No icon resolved: the ring stays empty.
	private static UiModifier Avatar(
		UiState<AssistWidgetState> state,
		UiLength size,
		UiState<UiResource?> icon,
		bool showsBadge,
		AssistWidgetLook look,
		AvatarMarks? marks = null)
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
							MainSize = _avatarIcon,
							Tint = look.IconColor is { } tint ? UiValue.Of(tint) : UiValue.None<string>()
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
				Children = [StateMark(state, marks?.Mark ?? _badge, marks?.MarkIcon ?? _stateIcon)]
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
						Content = () => Badge(state, marks?.Badge ?? _avatarBadge, marks?.BadgeText ?? _avatarBadgeText)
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

	private static UiModifier StateMark(UiState<AssistWidgetState> state, UiLength size, UiSize iconSize)
	{
		return new UiModifier
		{
			Key = "stateMark",
			Frame = new UiFrame { Width = size, Height = size },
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
								Size = iconSize,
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
