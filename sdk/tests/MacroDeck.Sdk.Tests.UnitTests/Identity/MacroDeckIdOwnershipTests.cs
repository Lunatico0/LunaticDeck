using MacroDeck.Sdk.Identity;

namespace MacroDeck.Sdk.Tests.UnitTests.Identity;

/// <summary>
/// Which integration ids a plugin may claim. A security boundary: a plugin that could claim an id outside
/// its own namespace could take over another plugin's integration, so the false-prefix and casing cases
/// are pinned as hard as the happy path.
/// </summary>
[TestFixture]
public class MacroDeckIdOwnershipTests
{
	[Test]
	public void A_plugin_owns_its_own_id()
	{
		Assert.That(MacroDeckId.IsOwnedBy("com.example.app", "com.example.app"), Is.True);
	}

	[Test]
	public void A_plugin_owns_a_direct_child_id()
	{
		Assert.That(MacroDeckId.IsOwnedBy("com.example.app.audio", "com.example.app"), Is.True);
	}

	[Test]
	public void A_plugin_owns_a_grandchild_id()
	{
		Assert.That(MacroDeckId.IsOwnedBy("com.example.app.audio.mixer", "com.example.app"), Is.True);
	}

	[TestCase("com.a.bc", "com.a.b")]
	[TestCase("com.a.b", "com.a.bc")]
	[TestCase("com.a.b-c", "com.a.b")]
	[TestCase("com.a", "com.a.b")]
	[TestCase("org.example.app", "com.example.app")]
	public void A_shared_text_prefix_is_not_ownership(string integrationId, string pluginId)
	{
		Assert.That(MacroDeckId.IsOwnedBy(integrationId, pluginId), Is.False);
	}

	[TestCase("")]
	[TestCase("com.example.app.")]
	[TestCase("com.example.app..audio")]
	[TestCase("com.example.app.Audio")]
	[TestCase("com.example.app.audio ")]
	[TestCase("com.example.app.audio\n")]
	[TestCase("com.example.app::audio")]
	public void An_empty_or_invalid_id_is_never_owned(string integrationId)
	{
		Assert.That(MacroDeckId.IsOwnedBy(integrationId, "com.example.app"), Is.False);
	}

	[Test]
	public void A_null_id_is_never_owned()
	{
		Assert.That(MacroDeckId.IsOwnedBy(null!, "com.example.app"), Is.False);
	}

	/// <summary>Owner ids are lowercase only, and the comparison is ordinal: a differently cased id is a
	/// different, invalid id, never a match.</summary>
	[TestCase("COM.EXAMPLE.APP", "com.example.app")]
	[TestCase("com.example.app.audio", "COM.EXAMPLE.APP")]
	[TestCase("com.example.app", "com.example.APP")]
	public void Ownership_is_case_sensitive(string integrationId, string pluginId)
	{
		Assert.That(MacroDeckId.IsOwnedBy(integrationId, pluginId), Is.False);
	}

	[Test]
	public void The_reserved_legacy_prefix_is_the_inherited_namespace()
	{
		Assert.That(MacroDeckId.ReservedLegacyPrefix, Is.EqualTo("app.macro-deck."));
	}

	[TestCase("app.macro-deck.obs")]
	[TestCase("app.macro-deck.widget-weather")]
	public void An_id_in_the_inherited_namespace_is_reserved(string id)
	{
		Assert.That(MacroDeckId.IsReservedLegacyId(id), Is.True);
	}

	[TestCase("com.example.app")]
	[TestCase("app.macro-decks.obs")]
	[TestCase("app.macro-deck")]
	[TestCase("App.Macro-Deck.obs")]
	[TestCase("")]
	public void An_id_outside_the_inherited_namespace_is_not_reserved(string id)
	{
		Assert.That(MacroDeckId.IsReservedLegacyId(id), Is.False);
	}

	[Test]
	public void A_null_id_is_not_reserved()
	{
		Assert.That(MacroDeckId.IsReservedLegacyId(null!), Is.False);
	}
}
