using MacroDeckHost.Application.Plugins;

namespace MacroDeckHost.Tests.UnitTests.Plugins;

[TestFixture]
internal sealed class FirstPartyPluginIdsTests
{
	[TestCase("com.codebypittana.lunaticdeck.obs-bridge", true)]
	[TestCase("com.codebypittana.lunaticdeck.sample.child", true)]
	[TestCase("com.codebypittana.lunaticdeck", false)]
	[TestCase("com.codebypittana.lunaticdeckx", false)]
	[TestCase("com.codebypittana.lunaticdeckx.sample", false)]
	[TestCase("COM.CODEBYPITTANA.LUNATICDECK.SAMPLE", false)]
	[TestCase("io.github.lunatico0.lunaticdeck.obs-bridge", true)]
	[TestCase("io.github.lunatico0.lunaticdeck.sample.child", true)]
	[TestCase("io.github.lunatico0.lunaticdeck", false)]
	[TestCase("io.github.lunatico0.lunaticdeckx", false)]
	[TestCase("io.github.lunatico0.lunaticdeckx.sample", false)]
	[TestCase("IO.GITHUB.LUNATICO0.LUNATICDECK.SAMPLE", false)]
	[TestCase("com.example.plugin", false)]
	public void Only_an_id_under_the_prefix_dot_included_is_first_party(string pluginId, bool expected)
	{
		Assert.That(FirstPartyPluginIds.IsFirstParty(pluginId), Is.EqualTo(expected));
	}
}
