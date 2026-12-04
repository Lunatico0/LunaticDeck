using System.Text.Json;
using System.Text.RegularExpressions;
using MacroDeck.Sdk.Batteries;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Application.Batteries;
using MacroDeckHost.Application.MusicPlayer;
using MacroDeckHost.Application.ScreenSavers;
using MacroDeckHost.Application.Ui.Resources;
using MacroDeckHost.Application.Variables;
using MacroDeckHost.Domain.Entities;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.LunaticDesign;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using MacroDeckHost.Widgets;
using MacroDeckHost.Widgets.ScreenSavers;

namespace MacroDeckHost.Tests.UnitTests.Widgets.Ui;

[TestFixture]
internal sealed class LunaticRestScreenSaverTests
{
	private const string Unanswered = "lunatic_assist_unanswered";

	private FakeBatteries _batteries = null!;
	private VariableRegistry _variables = null!;
	private VariableChangeNotifier _notifier = null!;
	private BuiltInScreenSaverProvider _provider = null!;

	[SetUp]
	public void SetUp()
	{
		_batteries = new FakeBatteries();
		_variables = new VariableRegistry();
		_notifier = new VariableChangeNotifier();
		_provider = new BuiltInScreenSaverProvider(new StubRegistry(),
			new StubStateCache(),
			new MusicPlayerVariants(new MusicPlayerPollNudge(new FakeIntegrationRegistry())),
			new StubArtworkService(),
			new StubPaletteExtractor(),
			new MusicPlayerStateNotifier(),
			new RecordingRenderSignals(),
			new FakeIntegrationRegistry(),
			new NoResources(),
			new FakeBatteryRegistry(_batteries),
			_variables,
			_notifier,
			TimeProvider.System,
			Serilog.Core.Logger.None);
	}

	[Test]
	public void It_is_offered_first_as_LunaticDeck_with_the_clock_options()
	{
		var first = _provider.GetScreenSavers()[0];

		Assert.Multiple(() =>
		{
			Assert.That(first.Id, Is.EqualTo("lunatic-rest"));
			Assert.That(BuiltInScreenSavers.LunaticRest, Is.EqualTo(BuiltInScreenSavers.ProviderId + "::lunatic-rest"));
			Assert.That(TestLocalization.Resolve(first.Name), Is.EqualTo("LunaticDeck"));
			Assert.That(first.HasConfiguration, Is.True);
			Assert.That(first.Interactive, Is.False);
		});
	}

	[Test]
	public async Task Its_configuration_is_the_clock_configuration()
	{
		var surface = new UiSurface
		{
			Kind = UiSurfaceKinds.Config,
			SessionMode = UiSessionModes.Exclusive,
			Attributes = new Dictionary<string, JsonElement>
			{
				[UiConfigSurfaceAttributes.EntryPoint]
					= JsonSerializer.SerializeToElement(UiConfigEntryPoints.ScreenSaverConfig),
				[UiConfigSurfaceAttributes.ScreenSaverId]
					= JsonSerializer.SerializeToElement(BuiltInScreenSavers.LunaticRest),
				[UiConfigSurfaceAttributes.ScreenSaverConfiguration] = JsonDocument.Parse("{}").RootElement
			}
		};

		await using var session = await _provider.CreateSessionAsync(
			new UiSessionRequest { Surface = surface, UiModelVersion = 1 },
			CancellationToken.None);
		var ids = Walk(session!.BuildTree().Root).Select(node => node.Id).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(ids, Has.Some.EndsWith("hourCycle"));
			Assert.That(ids, Has.Some.EndsWith("showSeconds"));
			Assert.That(ids, Has.Some.EndsWith("showDate"));
		});
	}

	[Test]
	public async Task It_shows_the_time_and_the_date_with_no_messages_no_devices_and_no_hint_of_its_own()
	{
		await using var session = await Open();
		var root = session.BuildTree().Root;

		Assert.Multiple(() =>
		{
			Assert.That(Walk(root).Count(node => node.Type == "macrodeck.dynamic-text"), Is.GreaterThanOrEqualTo(2));
			Assert.That(Walk(root).Where(node => node.Id.Contains("hint", StringComparison.OrdinalIgnoreCase)), Is.Empty);
			Assert.That(Find(root, "unansweredText"), Is.Null);
			Assert.That(Find(root, "batteries"), Is.Null);
		});
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("many")]
	[TestCase("0")]
	[TestCase("-3")]
	public async Task The_unanswered_message_is_hidden_unless_the_variable_is_a_positive_number(string? value)
	{
		if (value is not null)
		{
			SetUnanswered(value);
		}

		await using var session = await Open();

		Assert.That(Find(session.BuildTree().Root, "unansweredText"), Is.Null);
	}

	[TestCase("1", "Unanswered.One")]
	[TestCase("2", "Unanswered.Other")]
	public async Task The_unanswered_message_counts_the_messages_and_a_change_of_the_variable_updates_it(
		string value,
		string key)
	{
		await using var session = await Open();
		session.DrainPatches();

		SetUnanswered(value);

		var node = Find(session.BuildTree().Root, "unansweredText");
		Assert.Multiple(() =>
		{
			Assert.That(node, Is.Not.Null);
			Assert.That(node!.Properties["text"].GetRawText(), Does.Contain("ScreenSavers.LunaticRest.Unanswered"));
			Assert.That(node.Properties["text"].GetRawText(), Does.Contain(value));
			Assert.That(Find(session.BuildTree().Root, "assistMark"), Is.Not.Null);
			Assert.That(session.DrainPatches(), Is.Not.Empty);
		});
	}

	[Test]
	public async Task A_change_of_another_variable_leaves_the_screensaver_untouched()
	{
		await using var session = await Open();
		session.DrainPatches();

		_notifier.Publish("something_else");

		Assert.That(session.DrainPatches().SelectMany(patch => patch.Operations), Is.Empty);
	}

	[Test]
	public async Task Each_device_is_a_ring_with_its_percent_and_the_group_follows_the_registry()
	{
		_batteries.Set(FakeBatteries.Device("phone", "Pixel", 82), FakeBatteries.Device("pods", "Buds", 46));
		await using var session = await Open();
		var first = session.BuildTree().Root;
		session.DrainPatches();

		_batteries.Set(FakeBatteries.Device("phone", "Pixel", 70));
		var after = session.BuildTree().Root;

		Assert.Multiple(() =>
		{
			Assert.That(Dials(first), Has.Count.EqualTo(2));
			Assert.That(Percents(first), Is.EquivalentTo(new[] { "46%", "82%" }));
			Assert.That(Percents(after), Is.EqualTo(new[] { "70%" }));
			Assert.That(Dials(after), Has.Count.EqualTo(1));
			Assert.That(session.DrainPatches(), Is.Not.Empty);
		});
	}

	[Test]
	public async Task A_low_device_draws_in_the_danger_color_and_keeps_its_percent()
	{
		_batteries.Set(FakeBatteries.Device("pods", "Buds", 12), FakeBatteries.Device("phone", "Pixel", 82));
		await using var session = await Open();
		var percents = Walk(session.BuildTree().Root)
			.Where(node => node.Id.EndsWith("percent", StringComparison.Ordinal))
			.ToList();
		var low = percents.Single(node => node.Properties["text"].GetString() == "12%");
		var fine = percents.Single(node => node.Properties["text"].GetString() == "82%");

		Assert.Multiple(() =>
		{
			Assert.That(low.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(fine.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.InkMuted));
		});
	}

	[Test]
	public async Task Many_devices_stay_in_one_row_without_wrapping()
	{
		_batteries.Set([.. Enumerable.Range(0, 12).Select(i => FakeBatteries.Device($"d{i:00}", $"Device {i}", 50))]);
		await using var session = await Open();
		var row = Find(session.BuildTree().Root, "batteries")!;

		Assert.Multiple(() =>
		{
			Assert.That(row.Properties["direction"].GetString(), Is.EqualTo("horizontal"));
			Assert.That(row.Properties.ContainsKey("wrap"), Is.False);
			Assert.That(row.Children.Count, Is.EqualTo(8));
		});
	}

	[Test]
	public async Task The_assist_ring_lives_inside_the_mark_and_the_mark_has_its_own_size()
	{
		SetUnanswered("2");
		await using var session = await Open();
		var root = session.BuildTree().Root;
		var mark = Find(root, "assistMark")!;
		var rings = Walk(root).Where(node => node.Id.EndsWith("assistRing", StringComparison.Ordinal)).ToList();
		var inside = Walk(mark).Select(node => node.Id).ToHashSet();

		Assert.Multiple(() =>
		{
			Assert.That(rings, Is.Not.Empty);
			Assert.That(rings.All(node => inside.Contains(node.Id)), Is.True);
			Assert.That(Walk(mark).Any(node => node.Id.EndsWith("assistIcon", StringComparison.Ordinal)), Is.True);
			Assert.That(Walk(root).Any(node => node.Id.EndsWith("assistSized", StringComparison.Ordinal)), Is.True);
		});
	}

	[Test]
	public async Task Each_device_holds_its_own_ring_and_a_percent_that_never_ellipsizes()
	{
		_batteries.Set(FakeBatteries.Device("phone", "Pixel", 82), FakeBatteries.Device("pods", "Buds", null));
		await using var session = await Open();
		var root = session.BuildTree().Root;
		var devices = Walk(root).Where(node => Regex.IsMatch(node.Id, @"\.device-\d+$")).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(devices, Has.Count.EqualTo(2));
			Assert.That(devices.All(device => Dials(device).Count == 1), Is.True);
			Assert.That(devices.All(device => Walk(device).Any(node => node.Id.EndsWith("dialSized", StringComparison.Ordinal))),
				Is.True);
			Assert.That(Percents(root), Is.EquivalentTo(new[] { "82%", "--" }));

			foreach (var percent in Walk(root).Where(node => node.Id.EndsWith("percent", StringComparison.Ordinal)))
			{
				Assert.That(percent.Properties.ContainsKey("maxLines"), Is.False);
				Assert.That(percent.Properties.ContainsKey("width"), Is.False);
			}
		});
	}

	[Test]
	public async Task A_disposed_session_stops_listening_to_the_registry_and_the_variables()
	{
		var session = await Open();
		Assert.That(_batteries.SubscriberCount, Is.EqualTo(1));
		var changes = 0;
		session.Changed += (_, _) => changes++;

		await session.DisposeAsync();
		_batteries.Set(FakeBatteries.Device("phone", "Pixel", 40));
		SetUnanswered("3");

		Assert.Multiple(() =>
		{
			Assert.That(_batteries.SubscriberCount, Is.Zero);
			Assert.That(changes, Is.Zero);
		});
	}

	[Test]
	public async Task Each_dial_is_the_eight_segment_ring_lit_in_the_level_color()
	{
		_batteries.Set(FakeBatteries.Device("a", "Mouse", 82),
			FakeBatteries.Device("b", "Keys", 46),
			FakeBatteries.Device("c", "Buds", 12),
			FakeBatteries.Device("d", "Pad", 60, state: BatteryChargeState.Charging));
		await using var session = await Open();
		var devices = Walk(session.BuildTree().Root).Where(node => Regex.IsMatch(node.Id, @"\.device-\d+$")).ToList();

		var rings = devices.Select(device => Dials(device).Single()
				.Select(segment => segment.Properties["color"].GetString()!)
				.ToList())
			.ToList();

		Assert.Multiple(() =>
		{
			Assert.That(rings.All(ring => ring.Count == 8), Is.True);
			AssertRing(rings[0], 7, LunaticPalette.Success);
			AssertRing(rings[1], 4, LunaticPalette.Warning);
			AssertRing(rings[2], 1, LunaticPalette.Danger);
			AssertRing(rings[3], 5, LunaticPalette.Info);
		});
	}

	[Test]
	public async Task A_low_percent_is_written_in_danger_beside_the_short_ring_and_keeps_its_number()
	{
		_batteries.Set(FakeBatteries.Device("pods", "Buds", 12));
		await using var session = await Open();
		var percent = Find(session.BuildTree().Root, "percent")!;

		Assert.Multiple(() =>
		{
			Assert.That(percent.Properties["text"].GetString(), Is.EqualTo("12%"));
			Assert.That(percent.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.Danger));
		});
	}

	[Test]
	public async Task The_percent_is_drawn_in_a_monospaced_span()
	{
		_batteries.Set(FakeBatteries.Device("phone", "Pixel", 82));
		await using var session = await Open();
		var percent = Find(session.BuildTree().Root, "percent")!;
		var spans = percent.Properties["spans"].EnumerateArray().ToList();

		Assert.Multiple(() =>
		{
			Assert.That(spans, Has.Count.EqualTo(1));
			Assert.That(spans[0].GetProperty("text").GetString(), Is.EqualTo("82%"));
			Assert.That(spans[0].GetProperty("monospace").GetBoolean(), Is.True);
		});
	}

	[Test]
	public async Task The_assist_mark_is_a_teal_disc_with_an_amber_ring_and_a_chat_icon()
	{
		SetUnanswered("2");
		await using var session = await Open();
		var root = session.BuildTree().Root;
		var fill = Find(root, "assistFill")!;
		var ring = Find(root, "assistRing")!;
		var icon = Find(root, "assistIcon")!;

		Assert.Multiple(() =>
		{
			Assert.That(fill.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.Brand));
			Assert.That(ring.Properties["strokeColor"].GetString(), Is.EqualTo(LunaticPalette.Warning));
			Assert.That(icon.Properties["icon"].GetString(), Is.EqualTo(UiIcons.MessageSquare));
			Assert.That(icon.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.OnBrand));
			Assert.That(Find(root, "assistLetter"), Is.Null);
			Assert.That(Find(root, "unansweredText")!.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.InkMuted));
		});
	}

	[Test]
	public async Task The_clock_is_semibold_and_a_little_faded_and_the_date_is_muted_and_regular()
	{
		await using var session = await Open();
		var root = session.BuildTree().Root;
		var time = Find(root, ".time")!;
		var fade = Find(root, "timeFade")!;
		var date = Find(root, ".date")!;

		Assert.Multiple(() =>
		{
			Assert.That(time.Properties["weight"].GetString(), Is.EqualTo(UiComponentTextWeights.SemiBold));
			Assert.That(time.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.Ink));
			Assert.That(fade.Properties["opacity"].GetDouble(), Is.EqualTo(0.82));
			Assert.That(Walk(fade).Any(node => node.Id == time.Id), Is.True);
			Assert.That(date.Properties["color"].GetString(), Is.EqualTo(LunaticPalette.InkMuted));
			Assert.That(date.Properties["weight"].GetString(), Is.EqualTo(UiComponentTextWeights.Regular));
		});
	}

	private static List<List<UiNode>> Dials(UiNode root)
	{
		return
		[
			.. Walk(root)
				.Where(node => node.Id.EndsWith(".dial", StringComparison.Ordinal))
				.Select(dial => Walk(dial).Where(node => Regex.IsMatch(node.Id, @"\.seg\d$")).ToList())
		];
	}

	private static void AssertRing(List<string> colors, int lit, string color)
	{
		Assert.That(colors, Is.EqualTo(Enumerable.Range(0, 8).Select(i => i < lit ? color : LunaticPalette.ControlEdge)));
	}

	private async Task<IUiSession> Open()
	{
		var surface = new UiSurface
		{
			Kind = UiSurfaceKinds.ScreenSaver,
			SessionMode = UiSessionModes.Shared,
			Attributes = new Dictionary<string, JsonElement>
			{
				[UiScreenSaverSurfaceAttributes.DeviceId]
					= JsonSerializer.SerializeToElement(Guid.NewGuid().ToString()),
				[UiScreenSaverSurfaceAttributes.ScreenSaverId]
					= JsonSerializer.SerializeToElement(BuiltInScreenSavers.LunaticRest),
				[UiScreenSaverSurfaceAttributes.Configuration] = JsonDocument.Parse("{}").RootElement
			}
		};

		return (await _provider.CreateSessionAsync(new UiSessionRequest { Surface = surface, UiModelVersion = 1 },
			CancellationToken.None))!;
	}

	private void SetUnanswered(string value)
	{
		_variables.Upsert(new VariableEntity
		{
			Id = Guid.NewGuid(),
			Name = Unanswered,
			Scope = VariableScope.Global,
			Type = VariableType.Numeric,
			Classification = VariableClassification.User,
			Value = value,
			UpdatedAt = DateTime.UtcNow
		});
		_notifier.Publish(Unanswered);
	}

	private static List<string> Percents(UiNode root)
	{
		return
		[
			.. Walk(root)
				.Where(node => node.Id.EndsWith("percent", StringComparison.Ordinal))
				.Select(node => node.Properties["text"].GetString()!)
		];
	}

	private static UiNode? Find(UiNode root, string suffix)
	{
		return Walk(root).FirstOrDefault(node => node.Id.EndsWith(suffix, StringComparison.Ordinal));
	}

	private static IEnumerable<UiNode> Walk(UiNode node)
	{
		yield return node;

		foreach (var child in node.Children.SelectMany(Walk))
		{
			yield return child;
		}
	}

	private sealed class NoResources : IUiResourceStore
	{
		public UiResource Register(UiResourceRegistration registration)
		{
			return new UiResource
				{ ResourceId = registration.OwnerId + "/" + registration.Name, ContentHash = "sha256:00" };
		}

		public bool TryGet(string resourceId, out UiResourceContent content)
		{
			content = null!;
			return false;
		}

		public bool Remove(string resourceId)
		{
			return false;
		}
	}

	/// <summary>A registry whose reads and change signal come from the shared battery fake.</summary>
	internal sealed class FakeBatteryRegistry : IBatteryRegistry
	{
		private readonly FakeBatteries _inner;

		public FakeBatteryRegistry(FakeBatteries inner)
		{
			_inner = inner;
		}

		public IReadOnlyList<BatteryDeviceSnapshot> Devices => _inner.Devices;

		public event EventHandler<BatteryDevicesChangedEventArgs>? Changed
		{
			add => _inner.Changed += value;
			remove => _inner.Changed -= value;
		}

		public BatteryDeviceSnapshot? Find(string id)
		{
			return _inner.Find(id);
		}

		public void Publish(string ownerId, string? sessionId, IReadOnlyList<BatteryDevice> devices)
		{
		}

		public void Remove(string ownerId, IReadOnlyList<string> localIds)
		{
		}

		public void Sync(string ownerId, string? sessionId, IReadOnlyList<BatteryDevice> devices)
		{
		}

		public void RemoveAll(string ownerId)
		{
		}

		public void RemoveSession(string ownerId, string sessionId)
		{
		}

		public void SetProviderName(string ownerId, string providerName)
		{
		}
	}
}
