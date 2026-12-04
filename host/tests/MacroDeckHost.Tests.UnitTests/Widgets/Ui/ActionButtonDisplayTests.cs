using System.Globalization;
using System.Text.Json;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Application.Ui.Resources;
using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;
using MacroDeckHost.Domain.Widgets;
using MacroDeckHost.Widgets.ActionButton;
using Microsoft.Extensions.DependencyInjection;

namespace MacroDeckHost.Tests.UnitTests.Widgets.Ui;

[TestFixture]
public class ActionButtonDisplayTests
{
	private static readonly byte[] _pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

	private string _directory = null!;
	private UiResourceStore _store = null!;
	private ActionButtonDisplayState _display = null!;
	private int _reads;

	[SetUp]
	public void SetUp()
	{
		_directory = Path.Combine(Path.GetTempPath(), "display-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_directory);
		_store = new UiResourceStore();
		_reads = 0;
		_display = new ActionButtonDisplayState(_store,
			path =>
			{
				_reads++;

				return File.ReadAllBytes(path);
			});
	}

	[TearDown]
	public void TearDown()
	{
		_display.Dispose();
		Directory.Delete(_directory, true);
	}

	[Test]
	public void Image_mode_draws_a_valid_local_file_as_the_cover_backdrop()
	{
		var path = WriteFile("face.png", _pngBytes);
		var host = Render(new { preset = "display", displayMode = "image", displayValue = path }, path);
		var button = host.ById("actionButton");

		Assert.Multiple(() =>
		{
			Assert.That(button.HasProperty("source"), Is.True);
			Assert.That(button.Text("fit"), Is.EqualTo("cover"));
			var resourceId = button.Property("source")!.Value.GetProperty("resourceId").GetString()!;
			Assert.That(_store.TryGet(resourceId, out var content), Is.True);
			Assert.That(content.Content.ToArray(), Is.EqualTo(_pngBytes));
			Assert.That(content.MediaType, Is.EqualTo("image/png"));
		});
	}

	[TestCase("http://example.com/face.png")]
	[TestCase("https://example.com/face.png")]
	[TestCase("file:///C:/face.png")]
	[TestCase("data:image/png;base64,AAAA")]
	[TestCase("")]
	[TestCase("   ")]
	public void Image_mode_ignores_urls_and_empty_paths(string value)
	{
		var host = Render(new { preset = "display", displayMode = "image", displayValue = value }, value);

		Assert.Multiple(() =>
		{
			Assert.That(host.ById("actionButton").HasProperty("source"), Is.False);
			Assert.That(_display.Image.Peek(), Is.Null);
			Assert.That(_reads, Is.Zero);
		});
	}

	[Test]
	public void Image_mode_ignores_a_missing_file()
	{
		var path = Path.Combine(_directory, "nope.png");
		var host = Render(new { preset = "display", displayMode = "image", displayValue = path }, path);

		Assert.That(host.ById("actionButton").HasProperty("source"), Is.False);
	}

	[Test]
	public void Image_mode_ignores_a_disallowed_extension()
	{
		var path = WriteFile("notes.txt", _pngBytes);
		var host = Render(new { preset = "display", displayMode = "image", displayValue = path }, path);

		Assert.Multiple(() =>
		{
			Assert.That(host.ById("actionButton").HasProperty("source"), Is.False);
			Assert.That(_reads, Is.Zero);
		});
	}

	[Test]
	public void Image_mode_ignores_a_file_over_five_megabytes()
	{
		var path = WriteFile("big.png", new byte[(5 * 1024 * 1024) + 1]);
		var host = Render(new { preset = "display", displayMode = "image", displayValue = path }, path);

		Assert.Multiple(() =>
		{
			Assert.That(host.ById("actionButton").HasProperty("source"), Is.False);
			Assert.That(_reads, Is.Zero);
		});
	}

	[Test]
	public void Image_mode_accepts_a_file_of_exactly_five_megabytes()
	{
		var path = WriteFile("limit.png", new byte[5 * 1024 * 1024]);
		var host = Render(new { preset = "display", displayMode = "image", displayValue = path }, path);

		Assert.That(host.ById("actionButton").HasProperty("source"), Is.True);
	}

	[Test]
	public void The_same_path_without_changes_reads_the_file_once()
	{
		var path = WriteFile("face.png", _pngBytes);
		var config = Config(new { preset = "display", displayMode = "image", displayValue = path });

		_display.Update(config, path);
		var first = _display.Image.Peek();
		_display.Update(config, path);
		_display.Update(config, path);

		Assert.Multiple(() =>
		{
			Assert.That(_reads, Is.EqualTo(1));
			Assert.That(_display.Image.Peek(), Is.EqualTo(first));
		});
	}

	[Test]
	public void A_changed_file_is_read_again()
	{
		var path = WriteFile("face.png", _pngBytes);
		var config = Config(new { preset = "display", displayMode = "image", displayValue = path });

		_display.Update(config, path);
		File.WriteAllBytes(path, [.. _pngBytes, 9, 9, 9]);
		_display.Update(config, path);

		Assert.That(_reads, Is.EqualTo(2));
	}

	[Test]
	public void A_new_path_replaces_the_previous_resource_instead_of_adding_one()
	{
		var first = WriteFile("a.png", _pngBytes);
		var second = WriteFile("b.png", [.. _pngBytes, 7]);
		var config = Config(new { preset = "display", displayMode = "image", displayValue = first });

		_display.Update(config, first);
		var firstResource = _display.Image.Peek()!;
		_display.Update(config, second);
		var secondResource = _display.Image.Peek()!;

		Assert.Multiple(() =>
		{
			Assert.That(secondResource.ResourceId, Is.EqualTo(firstResource.ResourceId));
			Assert.That(secondResource.ContentHash, Is.Not.EqualTo(firstResource.ContentHash));
			_store.TryGet(secondResource.ResourceId, out var content);
			Assert.That(content.Content.Length, Is.EqualTo(_pngBytes.Length + 1));
		});
	}

	[Test]
	public void An_invalid_path_after_a_valid_one_releases_the_resource()
	{
		var path = WriteFile("face.png", _pngBytes);
		var config = Config(new { preset = "display", displayMode = "image", displayValue = path });

		_display.Update(config, path);
		var resourceId = _display.Image.Peek()!.ResourceId;
		_display.Update(config, "http://example.com/x.png");

		Assert.Multiple(() =>
		{
			Assert.That(_display.Image.Peek(), Is.Null);
			Assert.That(_store.TryGet(resourceId, out _), Is.False);
		});
	}

	[Test]
	public void Leaving_image_mode_releases_the_resource()
	{
		var path = WriteFile("face.png", _pngBytes);

		_display.Update(Config(new { preset = "display", displayMode = "image", displayValue = path }), path);
		var resourceId = _display.Image.Peek()!.ResourceId;
		_display.Update(Config(new { preset = "display", displayMode = "text", displayValue = path }), path);

		Assert.Multiple(() =>
		{
			Assert.That(_display.Image.Peek(), Is.Null);
			Assert.That(_store.TryGet(resourceId, out _), Is.False);
		});
	}

	[Test]
	public void Dispose_releases_the_resource()
	{
		var path = WriteFile("face.png", _pngBytes);

		_display.Update(Config(new { preset = "display", displayMode = "image", displayValue = path }), path);
		var resourceId = _display.Image.Peek()!.ResourceId;
		_display.Dispose();

		Assert.That(_store.TryGet(resourceId, out _), Is.False);
	}

	[Test]
	public void Without_the_display_preset_an_image_mode_changes_nothing()
	{
		var path = WriteFile("face.png", _pngBytes);
		var host = Render(new { displayMode = "image", displayValue = path }, path);
		var plain = Render(new { });

		Assert.Multiple(() =>
		{
			Assert.That(host.ById("actionButton").HasProperty("source"), Is.False);
			Assert.That(_display.Image.Peek(), Is.Null);
			Assert.That(_reads, Is.Zero);
			Assert.That(host.Describe(), Is.EqualTo(plain.Describe()));
		});
	}

	[Test]
	public void Without_the_display_preset_value_and_progress_modes_change_nothing()
	{
		var plain = Render(new { }).Describe();

		Assert.Multiple(() =>
		{
			Assert.That(Render(new { displayMode = "value", displayValue = "42" }, "42").Describe(),
				Is.EqualTo(plain));
			Assert.That(Render(new { displayMode = "progress", displayValue = "42" }, "42").Describe(),
				Is.EqualTo(plain));
			Assert.That(Render(new { preset = "other", displayMode = "value", displayValue = "42" }, "42").Describe(),
				Is.EqualTo(plain));
		});
	}

	[Test]
	public void Text_mode_and_a_missing_mode_render_as_a_plain_button()
	{
		var plain = Render(new { preset = "display", label = "Hi" }).Describe();

		Assert.That(Render(new { preset = "display", label = "Hi", displayMode = "text", displayValue = "42" }, "42")
			.Describe(),
			Is.EqualTo(plain));
	}

	[Test]
	public void Value_mode_draws_the_value_as_large_text()
	{
		var host = Render(new { preset = "display", displayMode = "value", displayValue = "72 C" }, "72 C");
		var value = ValueText(host, "72 C");

		Assert.Multiple(() =>
		{
			Assert.That(value, Is.Not.Null);
			Assert.That(value!.Property("size")!.Value.GetProperty("basis").GetDouble(), Is.EqualTo(0.32).Within(1e-9));
			Assert.That(value.Text("align"), Is.EqualTo(UiComponentAlignments.Center));
		});
	}

	[Test]
	public void Value_mode_draws_the_label_on_top_of_the_value()
	{
		var host = Render(new { preset = "display", displayMode = "value", displayValue = "72", label = "CPU" }, "72");

		Assert.Multiple(() =>
		{
			Assert.That(ValueText(host, "72"), Is.Not.Null);
			Assert.That(ValueText(host, "CPU"), Is.Not.Null);
		});
	}

	[Test]
	public void Value_mode_with_an_empty_value_draws_nothing()
	{
		var host = Render(new { preset = "display", displayMode = "value", displayValue = "" }, "");

		Assert.Multiple(() =>
		{
			Assert.That(host.ByType(UiComponents.Text).Where(node => !string.IsNullOrEmpty(node.Text("text"))),
				Is.Empty);
			Assert.That(host.ByType(UiMacroDeckComponents.ProgressBar), Is.Empty);
		});
	}

	[TestCase("42", 42.0)]
	[TestCase("42.5", 42.5)]
	[TestCase("42%", 42.0)]
	[TestCase(" 42 % ", 42.0)]
	[TestCase("120", 100.0)]
	[TestCase("-5", 0.0)]
	[TestCase("abc", 0.0)]
	[TestCase("", 0.0)]
	[TestCase("NaN", 0.0)]
	public void Progress_mode_draws_a_bar_with_the_clamped_percentage(string value, double expected)
	{
		var host = Render(new { preset = "display", displayMode = "progress", displayValue = value }, value);
		var bar = host.SingleByType(UiMacroDeckComponents.ProgressBar);
		var reference = bar.Property("value")!.Value.GetProperty("$progress");
		var fraction = reference.GetProperty("positionMs").GetDouble() / reference.GetProperty("durationMs").GetDouble();

		Assert.That(fraction * 100, Is.EqualTo(expected).Within(1e-6));
	}

	[Test]
	public void Progress_mode_keeps_the_label_visible()
	{
		var host = Render(new { preset = "display", displayMode = "progress", displayValue = "10", label = "Disk" },
			"10");

		Assert.That(ValueText(host, "Disk"), Is.Not.Null);
	}

	[Test]
	public void Percent_parsing_uses_the_invariant_culture()
	{
		var previous = Thread.CurrentThread.CurrentCulture;

		try
		{
			Thread.CurrentThread.CurrentCulture = new CultureInfo("es-AR");

			Assert.Multiple(() =>
			{
				Assert.That(ActionButtonDisplayState.ParsePercent("42.5"), Is.EqualTo(42.5));
				Assert.That(ActionButtonDisplayState.ParsePercent("42,5"), Is.Zero);
			});
		}
		finally
		{
			Thread.CurrentThread.CurrentCulture = previous;
		}
	}

	private static UiTestNode? ValueText(UiTestHost host, string text)
	{
		return host.ByType(UiComponents.Text).FirstOrDefault(node => node.Text("text") == text);
	}

	[Test]
	public async Task The_driver_rerenders_a_templated_display_value_when_a_variable_changes()
	{
		var signals = new WidgetRenderSignals();
		var variables = new FakeVariableLabelService { X = "1" };
		var config = Config(new { preset = "display", displayMode = "value", displayValue = "{{ vars.x }}" });
		await using var services = new ServiceCollection().AddScoped<ILabelTextService>(_ => variables)
			.BuildServiceProvider();
		await using var driver = new ActionButtonDisplayDriver(_display,
			signals,
			services.GetRequiredService<IServiceScopeFactory>(),
			() => config,
			Guid.NewGuid().ToString(),
			apply => apply());

		driver.Sync(true);
		await WaitForAsync(() => _display.Text.Peek() == "1");

		variables.X = "2";
		signals.RaiseVariableChanged();
		await WaitForAsync(() => _display.Text.Peek() == "2");

		Assert.That(_display.Text.Peek(), Is.EqualTo("2"));
	}

	[Test]
	public async Task The_driver_stops_listening_once_the_display_value_is_plain_text()
	{
		var signals = new WidgetRenderSignals();
		var variables = new FakeVariableLabelService { X = "1" };
		var config = Config(new { preset = "display", displayMode = "value", displayValue = "{{ vars.x }}" });
		await using var services = new ServiceCollection().AddScoped<ILabelTextService>(_ => variables)
			.BuildServiceProvider();
		await using var driver = new ActionButtonDisplayDriver(_display,
			signals,
			services.GetRequiredService<IServiceScopeFactory>(),
			() => config,
			Guid.NewGuid().ToString(),
			apply => apply());

		driver.Sync(true);
		await WaitForAsync(() => _display.Text.Peek() == "1");

		config = Config(new { preset = "display", displayMode = "value", displayValue = "fixed" });
		driver.Sync(true);
		var rendersBefore = variables.Renders;

		variables.X = "2";
		signals.RaiseVariableChanged();
		await Task.Delay(300);

		Assert.Multiple(() =>
		{
			Assert.That(_display.Text.Peek(), Is.EqualTo("fixed"));
			Assert.That(variables.Renders, Is.EqualTo(rendersBefore));
		});
	}

	private static async Task WaitForAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);

		while (!condition() && DateTime.UtcNow < deadline)
		{
			await Task.Delay(20);
		}
	}

	/// <summary>Renders a <c>{{ vars.x }}</c> template to the current <see cref="X" />, counting renders.</summary>
	private sealed class FakeVariableLabelService : ILabelTextService
	{
		private int _renders;

		public string X { get; set; } = string.Empty;

		public int Renders => Volatile.Read(ref _renders);

		public Task<LabelTexts> ResolveTexts(
			Guid widgetId,
			string state,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task<string?> ResolvePreview(
			LabelImagePreviewRequest request,
			CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _renders);

			return Task.FromResult<string?>(request.Label == "{{ vars.x }}" ? X : request.Label);
		}
	}

	private string WriteFile(string name, byte[] content)
	{
		var path = Path.Combine(_directory, name);
		File.WriteAllBytes(path, content);

		return path;
	}

	private static ActionButtonWidgetData Config(object data)
	{
		return ActionButtonWidgetData.Parse(JsonSerializer.SerializeToElement(data));
	}

	private UiTestHost Render(object data, string? rendered = null)
	{
		var config = Config(data);

		_display.Update(config, rendered);

		var activeState = new UiState<string?>(config.InitialStateId);
		var element = ActionButtonWidgetView.Build(new UiState<ActionButtonWidgetData>(config),
			activeState,
			new UiState<string?>(config.Resolve(activeState.Peek()).Label),
			new UiState<IReadOnlyList<string?>>(config.Resolve(activeState.Peek())
				.ExtraLabels.Select(label => label.Text)
				.ToList()),
			new UiState<IReadOnlyDictionary<WidgetIconReference, UiResource>>(
				new Dictionary<WidgetIconReference, UiResource>()),
			new UiState<WidgetIconResolution>(WidgetIconResolution.Inactive),
			null,
			[],
			display: _display);

		return UiTestHost.Render(element,
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
	}
}
