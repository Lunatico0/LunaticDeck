using System.Text.Json;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

// The Assist widget behaves like any deck button: the user can give it an action (a short press, a long press...)
// through the same flows editor the other widgets use. A press the tree claims (a quick reply button) goes to
// the tree and runs no flow, so the replies keep working.
[TestFixture]
internal sealed class AssistWidgetFlowsTests
{
	private readonly List<string> _sent = [];

	[SetUp]
	public void SetUp()
	{
		_sent.Clear();
	}

	[Test]
	public void Descriptor_RunsTheUsersFlows_AndHasAConfigurationSurface()
	{
		var descriptor = AssistWidgetType.Descriptor();

		Assert.Multiple(() =>
		{
			Assert.That(descriptor.SupportsFlows, Is.True);
			Assert.That(descriptor.HasConfiguration, Is.True);
			Assert.That(descriptor.DefaultShortPressAction, Is.Null, "A press with no action of the user's does nothing.");
			Assert.That(descriptor.DataSchema, Is.Not.Null.And.Not.Empty);
		});
	}

	[Test]
	public void Descriptor_SchemaAllowsFlowsAsArrayOrString()
	{
		using var schema = JsonDocument.Parse(AssistWidgetType.Descriptor().DataSchema!);
		var flows = schema.RootElement.GetProperty("properties").GetProperty("flows").GetProperty("type");
		var types = flows.EnumerateArray().Select(type => type.GetString()).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(types, Is.EquivalentTo(new[] { "string", "array" }));
			Assert.That(schema.RootElement.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.False,
				Is.False, "Other keys, like the border, must still be accepted.");
		});
	}

	[Test]
	public void TheProvider_DeclaresAConfigSurface()
	{
		var provider = new AssistUiProvider(new FakeSource());

		Assert.That(provider.Surfaces.Select(surface => surface.Kind),
			Is.EquivalentTo(new[] { UiSurfaceKinds.Widget, UiSurfaceKinds.Preview, UiSurfaceKinds.Config }));
	}

	[Test]
	public async Task TheConfigSurface_OffersTheFlowsEditor_SeededWithTheStoredFlows()
	{
		var provider = new AssistUiProvider(new FakeSource());
		var data = JsonSerializer.SerializeToElement(new { flows = new object[] { new { trigger = "onShortPress" } } });

		await using var session = await provider.CreateSessionAsync(ConfigRequest(data), CancellationToken.None);

		var editors = Walk(session!.BuildTree().Root).Where(node => node.Type == UiConfigPrimitives.ActionsListEditor).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(editors, Has.Count.EqualTo(1));
			Assert.That(editors[0].Properties[UiComponentProperties.Value].GetRawText(), Does.Contain("onShortPress"));
		});
	}

	[Test]
	public async Task TheConfigSurface_ReadsFlowsStoredAsAJsonString()
	{
		var provider = new AssistUiProvider(new FakeSource());
		var data = JsonSerializer.SerializeToElement(new { flows = "[{\"trigger\":\"onLongPress\"}]" });

		await using var session = await provider.CreateSessionAsync(ConfigRequest(data), CancellationToken.None);

		var editor = Walk(session!.BuildTree().Root).Single(node => node.Type == UiConfigPrimitives.ActionsListEditor);
		Assert.That(editor.Properties[UiComponentProperties.Value].GetRawText(), Does.Contain("onLongPress"));
	}

	[Test]
	public async Task TheConfigSurface_ForAnotherWidgetType_IsNotOurs()
	{
		var provider = new AssistUiProvider(new FakeSource());

		var session = await provider.CreateSessionAsync(ConfigRequest(JsonSerializer.SerializeToElement(new { }), "app.macro-deck.ping::ping-status"),
			CancellationToken.None);

		Assert.That(session, Is.Null);
	}

	[Test]
	public void Small_ClaimsNoPress_SoATapRunsTheUsersFlow()
	{
		var host = Render(Waiting("Revisá el PR", "Sí", "No"), 1, 1);

		// Only what is drawn at 1x1: ById and the walk also reach the layouts the box does not show.
		var accepted = All(host.Root).Where(node => host.ByType(node.Type).Contains(node))
			.Where(node => node.Raise(UiComponentEvents.Press).IsAccepted).Select(node => node.Id).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(accepted, Is.Empty);
			Assert.That(_sent, Is.Empty);
		});
	}

	[TestCase(2, 1)]
	[TestCase(2, 2)]
	[TestCase(4, 2)]
	public void ReplyButtons_StillClaimThePress_SoTheyKeepSendingTheReply(int columns, int rows)
	{
		var host = Render(Waiting("Revisá el PR", "Sí", "No"), columns, rows);

		var button = host.ByType(UiComponents.Button)[0];
		var result = button.Raise(UiComponentEvents.Press);

		Assert.Multiple(() =>
		{
			Assert.That(result.IsAccepted, Is.True);
			Assert.That(_sent, Is.EqualTo(new[] { "Sí" }));
		});
	}

	private UiTestHost Render(AssistDeck deck, int columns, int rows)
	{
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc));
		var host = UiTestHost.Render(
			AssistWidgetView.Build(state, Reply, UiWidgetSafeArea.DefaultCornerRadius),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private UiEventOutcome Reply(string text)
	{
		_sent.Add(text);
		return UiEventOutcome.Accepted;
	}

	private static AssistDeck Waiting(string summary, params string[] suggestions)
	{
		return new AssistDeck(AssistState.Waiting, 1, new AssistLast("c-1", summary, summary, suggestions, null));
	}

	private static UiSessionRequest ConfigRequest(JsonElement data, string? widgetType = null)
	{
		return new UiSessionRequest
		{
			UiModelVersion = 1,
			Surface = new UiSurface
			{
				Kind = UiSurfaceKinds.Config,
				SessionMode = UiSessionModes.Exclusive,
				Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
				{
					[UiConfigSurfaceAttributes.EntryPoint] = JsonSerializer.SerializeToElement(UiConfigEntryPoints.WidgetConfig),
					[UiConfigSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(widgetType ?? AssistWidgetType.QualifiedId),
					[UiConfigSurfaceAttributes.WidgetData] = data
				}
			}
		};
	}

	private static IEnumerable<UiNode> Walk(UiNode node)
	{
		return new[] { node }.Concat(node.Children.SelectMany(Walk)).Concat(node.Fallback is null ? [] : Walk(node.Fallback));
	}

	private static IEnumerable<UiTestNode> All(UiTestNode node)
	{
		return new[] { node }.Concat(node.Children.SelectMany(All));
	}

	private sealed class FakeSource : IAssistDeckSource
	{
		public AssistDeck Current { get; set; } = AssistDeck.Off;

		public event EventHandler? Changed
		{
			add { }
			remove { }
		}

		public Task<AssistSendOutcome> SendAsync(string conversationId, string text, CancellationToken cancellationToken)
		{
			return Task.FromResult(AssistSendOutcome.Sent);
		}
	}
}
