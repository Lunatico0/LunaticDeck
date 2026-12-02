using MacroDeckHost.Infrastructure.SystemIntegrations;
using MacroDeckHost.Infrastructure.SystemIntegrations.Widgets;

namespace MacroDeckHost.Tests.UnitTests.Widgets;

[TestFixture]
internal sealed class WidgetIntegrationDiscoveryTests
{
	[Test]
	public void The_host_discovery_finds_the_widget_integration()
	{
		var discovered = BuiltInIntegrations.Discover(Serilog.Log.Logger);

		var widget = discovered.OfType<WidgetIntegration>().SingleOrDefault();
		Assert.That(widget, Is.Not.Null, "the Widget integration was not discovered");
		Assert.Multiple(() =>
		{
			Assert.That(widget!.Id, Is.EqualTo(WidgetIntegration.IntegrationId));
			Assert.That(widget.Actions, Is.Not.Empty);
		});
	}

	[TestCase("app.macro-deck.jellyfin")]
	[TestCase("app.macro-deck.imap")]
	[TestCase("app.macro-deck.feeds")]
	[TestCase("app.macro-deck.sinusbot")]
	public void A_removed_built_in_integration_is_not_registered(string removedId)
	{
		var discovered = BuiltInIntegrations.Discover(Serilog.Log.Logger);

		Assert.That(discovered.Select(integration => integration.Id), Does.Not.Contain(removedId));
	}
}
