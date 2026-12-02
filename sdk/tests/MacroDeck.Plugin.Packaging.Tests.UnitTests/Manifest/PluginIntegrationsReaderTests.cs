using MacroDeck.Plugin.Packaging.Manifest;

namespace MacroDeck.Plugin.Packaging.Tests.UnitTests.Manifest;

[TestFixture]
internal sealed class PluginIntegrationsReaderTests
{
	private const string PluginId = "com.a.b";

	private string _root = null!;
	private string _versionDirectory = null!;

	[SetUp]
	public void SetUp()
	{
		_root = Path.Combine(Path.GetTempPath(), "md-integrations-tests-" + Guid.NewGuid().ToString("N"));
		_versionDirectory = Path.Combine(_root, PluginId, "versions", "1.0.0");
		Directory.CreateDirectory(_versionDirectory);
		File.WriteAllText(Path.Combine(_versionDirectory, "app"), "#!/bin/sh\n");
	}

	[TearDown]
	public void TearDown()
	{
		Directory.Delete(_root, true);
	}

	[Test]
	public void A_manifest_without_integrations_reads_as_before_with_none_declared()
	{
		var result = Read(null);

		Assert.That(result.Success, Is.True, result.ErrorMessage);
		Assert.That(result.Manifest!.Integrations, Is.Null);
	}

	[Test]
	public void An_empty_integrations_list_is_accepted()
	{
		var result = Read("[]");

		Assert.That(result.Success, Is.True, result.ErrorMessage);
		Assert.That(result.Manifest!.Integrations, Is.Empty);
	}

	[Test]
	public void The_plugins_own_id_and_a_child_are_read_in_order_with_their_display_names()
	{
		var result = Read("""
                          [
                            { "id": "com.a.b", "displayName": "Main" },
                            { "id": "com.a.b.audio" }
                          ]
                          """);

		Assert.That(result.Success, Is.True, result.ErrorMessage);
		Assert.That(result.Manifest!.Integrations!.Select(entry => (entry.Id, entry.DisplayName)),
			Is.EqualTo(new (string, string?)[] { ("com.a.b", "Main"), ("com.a.b.audio", null) }));
	}

	[Test]
	public void An_id_the_plugin_does_not_own_is_rejected()
	{
		AssertRejected(Read("""[ { "id": "com.other.app" } ]"""));
	}

	[Test]
	public void A_false_prefix_is_rejected_because_ownership_is_by_whole_segments()
	{
		AssertRejected(Read("""[ { "id": "com.a.bc" } ]"""));
	}

	[TestCase("Com.A.B")]
	[TestCase("com")]
	[TestCase("com.a.b.")]
	[TestCase("com.a.b.Audio")]
	[TestCase("")]
	public void An_invalid_id_is_rejected(string id)
	{
		AssertRejected(Read($$"""[ { "id": "{{id}}" } ]"""));
	}

	[Test]
	public void A_repeated_id_is_rejected()
	{
		AssertRejected(Read("""
                            [
                              { "id": "com.a.b.audio" },
                              { "id": "com.a.b.audio", "displayName": "Again" }
                            ]
                            """));
    }

    [Test]
    public void A_null_entry_is_rejected()
    {
        AssertRejected(Read("[ null ]"));
    }

    [Test]
    public void A_reserved_legacy_id_is_left_for_the_host_to_decide_and_is_not_rejected_here()
    {
        var result = Read("""[ { "id": "app.macro-deck.x" } ]""");

		Assert.That(result.Success, Is.True, result.ErrorMessage);
		Assert.That(result.Manifest!.Integrations!.Single().Id, Is.EqualTo("app.macro-deck.x"));
	}

	private PluginManifestReadResult Read(string? integrations)
	{
		var declaration = integrations is null ? string.Empty : ", \"integrations\": " + integrations;
		var path = Path.Combine(_versionDirectory, "manifest.json");

		File.WriteAllText(path,
			$$"""
              {
                "manifestVersion": 1,
                "id": "{{PluginId}}",
                "name": "Example",
                "version": "1.0.0",
                "entrypoints": { "{{PluginRuntimeIdentifiers.Current}}": { "executable": "app" } }
                {{declaration}}
              }
              """);

		return new PluginManifestReader().Read(path, PluginId, "1.0.0");
	}

	private static void AssertRejected(PluginManifestReadResult result)
	{
		Assert.Multiple(() =>
		{
			Assert.That(result.Success, Is.False);
			Assert.That(result.Error, Is.EqualTo(PluginManifestError.InvalidIntegration));
		});
	}
}
