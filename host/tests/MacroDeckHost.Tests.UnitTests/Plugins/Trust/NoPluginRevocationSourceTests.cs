using MacroDeckHost.Application.Plugins.Trust;
using MacroDeckHost.Infrastructure.Plugins.Trust;

namespace MacroDeckHost.Tests.UnitTests.Plugins.Trust;

[TestFixture]
internal sealed class NoPluginRevocationSourceTests
{
	[Test]
	public async Task Check_reports_not_revoked_for_any_certificate()
	{
		var source = new NoPluginRevocationSource();

		var result = await source.CheckAsync("cert-1", "issuer-1");

		Assert.That(result.Status, Is.EqualTo(PluginRevocationStatus.NotRevoked));
		Assert.That(result.Message, Is.Null);
	}
}
