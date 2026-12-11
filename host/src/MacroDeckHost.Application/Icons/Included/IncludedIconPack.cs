using System.Security.Cryptography;
using System.Text;

namespace MacroDeckHost.Application.Icons.Included;

public static class IncludedIconPack
{
	public const string SourceId = "macrodeck:included";

	public const string Cpu = "cpu";
	public const string MemoryStick = "memory-stick";
	public const string Gpu = "gpu";
	public const string Battery = "battery";

	public static readonly Guid PackId = new("0199b6f2-7c1e-7a3d-9e51-5f0c2a8d4b61");

	// The one list of included icons. Each name is a Lucide icon (ISC) copied to Infrastructure/IconPacks/Included/<name>.svg;
	// the editor's picker keeps matching search terms for the same names (included-icon-search-terms.ts).
	public static IReadOnlyList<string> Names { get; } =
	[
		Cpu, MemoryStick, Gpu, "hard-drive", "server", "network", "wifi", Battery, "battery-charging", "thermometer",
		"fan", "gauge", "activity", "droplet", "zap", "power", "sun", "moon", "cloud", "volume-2", "mic",
		"headphones", "music", "monitor", "play", "skip-back", "skip-forward", "headset", "speaker",
		"monitor-speaker", "bluetooth", "mic-off", "mic-vocal", "volume", "volume-1", "volume-x", "volume-off",
		"audio-lines", "audio-waveform", "usb", "cast", "radio", "disc", "music-2", "music-3", "music-4", "airplay",
		"bluetooth-connected", "bluetooth-off", "ear", "pause", "square", "circle-stop", "rewind", "fast-forward",
		"shuffle", "repeat", "repeat-1", "list-music", "camera", "video", "video-off", "film", "tv", "clapperboard",
		"circle-play", "circle-pause", "list-plus", "image", "microchip", "laptop", "smartphone", "tablet",
		"keyboard", "mouse", "printer", "settings", "wrench", "terminal", "folder", "folder-open", "file", "save",
		"trash", "refresh-cw", "download", "upload", "lock", "lock-open", "shield", "shield-check", "key",
		"power-off", "sliders-horizontal", "database", "monitor-off", "cable", "plug-zap", "circuit-board",
		"app-window", "layout-grid", "layout-dashboard", "globe", "mail", "calendar", "clock", "message-square",
		"message-circle", "phone", "bell", "bell-off", "bookmark", "map", "map-pin", "search", "star", "heart",
		"gamepad-2", "joystick", "puzzle", "rocket", "link", "external-link", "share-2", "send", "user", "users",
		"timer", "alarm-clock", "arrow-up", "arrow-down", "arrow-left", "arrow-right", "arrow-up-right",
		"arrow-up-left", "arrow-down-right", "arrow-down-left", "arrow-big-up", "arrow-big-down", "arrow-big-left",
		"arrow-big-right", "chevron-up", "chevron-down", "chevron-left", "chevron-right", "chevrons-up",
		"chevrons-down", "chevrons-left", "chevrons-right", "corner-down-left", "corner-down-right", "corner-up-left",
		"corner-up-right", "move", "undo-2", "redo-2", "rotate-cw", "rotate-ccw", "refresh-ccw", "arrow-left-right",
		"maximize", "minimize", "wifi-off", "wifi-high", "router", "signal", "battery-full", "battery-medium",
		"battery-low", "battery-warning", "plug", "unplug", "zap-off", "sunrise", "sunset", "cloud-rain", "cloud-sun",
		"snowflake", "wind", "flame", "lightbulb", "lightbulb-off", "lamp", "lamp-desk", "house", "door-open",
		"door-closed", "air-vent", "tv-minimal", "check", "x", "plus", "minus", "circle", "triangle", "info",
		"triangle-alert", "circle-alert", "circle-check", "circle-x", "square-check", "badge-check", "ban", "flag",
		"bug", "sparkles", "eye", "eye-off", "hand", "thumbs-up", "trophy", "gift", "coffee", "file-text",
		"clipboard", "copy", "scissors", "pencil", "pen-line", "type", "list", "list-checks", "list-todo", "notebook",
		"code", "code-xml", "git-branch", "bot", "brain", "square-terminal", "chart-line", "chart-bar", "chart-pie",
		"chart-area", "trending-up", "trending-down", "car", "plane", "navigation", "compass", "funnel", "layers",
		"menu", "ellipsis", "zoom-in", "scan", "target", "webcam", "presentation", "projector", "gamepad",
		"circle-question-mark", "file-music", "radio-tower", "radio-receiver", "mic-audio-lines", "mic-signal",
		"monitor-play", "monitor-dot", "monitor-smartphone", "laptop-minimal", "smartphone-charging",
		"tablet-smartphone", "keyboard-music", "piano", "guitar", "drum", "cassette-tape", "camera-off",
		"mouse-pointer", "mouse-pointer-click", "headphone-off", "calendar-days", "layout-list", "layout-panel-left",
		"trash-off", "wifi-pen"
	];

	// Name-based, so host code and stored widget data can name an included icon without a lookup and the id
	// survives every re-sync of the pack.
	public static Guid IconId(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{PackId:N}/{name}"));
		var bytes = hash.AsSpan(0, 16).ToArray();
		bytes[6] = (byte)(bytes[6] & 0x0F | 0x50);
		bytes[8] = (byte)(bytes[8] & 0x3F | 0x80);

		return new Guid(bytes, true);
	}
}
