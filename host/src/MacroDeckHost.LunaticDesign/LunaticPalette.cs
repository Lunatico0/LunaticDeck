namespace MacroDeckHost.LunaticDesign;

/// <summary>
/// Lunatic Console colors for widgets built in C#. Every value mirrors a token in
/// lunatic/design/tokens/lunatic-console.tokens.css (rule 6); LunaticPaletteTests
/// fails when one drifts. No other Lunatic file writes a hex color.
/// </summary>
public static class LunaticPalette
{
	/// <summary>--brand: teal fill, the primary button and the Assist mark.</summary>
	public const string Brand = "#14b8a6";

	/// <summary>--brand-ink: teal icon and text: on.</summary>
	public const string BrandInk = "#2dd4bf";

	/// <summary>--on-brand: text drawn over --brand.</summary>
	public const string OnBrand = "#03201c";

	/// <summary>--pill-fill: default fill of the Assist reply pills.</summary>
	public const string PillFill = "#0f766e";

	/// <summary>--pill-ink: default text over --pill-fill.</summary>
	public const string PillInk = "#ffffff";

	/// <summary>--surface: keys, widgets and panels.</summary>
	public const string Surface = "#0d171b";

	/// <summary>--surface-raised: dialogs, menus and notices.</summary>
	public const string SurfaceRaised = "#142228";

	/// <summary>--ink: main text.</summary>
	public const string Ink = "#e8f1ef";

	/// <summary>--ink-muted: secondary text and labels; also "off".</summary>
	public const string InkMuted = "#9db0ad";

	/// <summary>--danger: warnings only (unanswered badge, low battery).</summary>
	public const string Danger = "#fb7185";

	/// <summary>--on-danger: text and icons drawn over --danger.</summary>
	public const string OnDanger = "#2a0710";

	/// <summary>--warning: waiting for an answer.</summary>
	public const string Warning = "#fbbf24";

	/// <summary>--success: connected, nothing pending.</summary>
	public const string Success = "#4ade80";

	/// <summary>--info: thinking, loading.</summary>
	public const string Info = "#7dd3fc";

	/// <summary>--control-edge: field borders; also the unlit segments of a battery ring.</summary>
	public const string ControlEdge = "#5f7d79";

	/// <summary>--offline-opacity: a widget whose server does not answer.</summary>
	public const double OfflineOpacity = 0.6;

	/// <summary>--radius-pill: fully rounded ends, in reference pixels; a shape clamps it to half its smaller side.</summary>
	public const double RadiusPill = 999;

	/// <summary>Token name to radius, for the drift test.</summary>
	public static IReadOnlyDictionary<string, double> Radii { get; } = new Dictionary<string, double>
	{
		["--radius-pill"] = RadiusPill,
	};

	/// <summary>Token name to color, for the drift test.</summary>
	public static IReadOnlyDictionary<string, string> Colors { get; } = new Dictionary<string, string>
	{
		["--brand"] = Brand,
		["--brand-ink"] = BrandInk,
		["--on-brand"] = OnBrand,
		["--pill-fill"] = PillFill,
		["--pill-ink"] = PillInk,
		["--surface"] = Surface,
		["--surface-raised"] = SurfaceRaised,
		["--ink"] = Ink,
		["--ink-muted"] = InkMuted,
		["--danger"] = Danger,
		["--on-danger"] = OnDanger,
		["--warning"] = Warning,
		["--success"] = Success,
		["--info"] = Info,
		["--control-edge"] = ControlEdge,
	};

	/// <summary>Token name to opacity, for the drift test.</summary>
	public static IReadOnlyDictionary<string, double> Opacities { get; } = new Dictionary<string, double>
	{
		["--offline-opacity"] = OfflineOpacity,
	};
}
