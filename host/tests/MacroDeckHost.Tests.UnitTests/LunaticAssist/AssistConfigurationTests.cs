using MacroDeck.Sdk.ConfigFlow;
using MacroDeckHost.Integrations.LunaticAssist.Configuration;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

public class AssistConfigurationTests
{
	[TestCase(null, "http://127.0.0.1:4521/")]
	[TestCase("", "http://127.0.0.1:4521/")]
	[TestCase("ftp://127.0.0.1:4521", "http://127.0.0.1:4521/")]
	[TestCase("no es una url", "http://127.0.0.1:4521/")]
	[TestCase("http://127.0.0.1:5000", "http://127.0.0.1:5000/")]
	[TestCase(" http://pc.local:4521/assist ", "http://pc.local:4521/assist/")]
	public void Resolve_FallsBackToTheDefaultAddress(string? stored, string expected)
	{
		Assert.That(AssistEndpoint.Resolve(stored).AbsoluteUri, Is.EqualTo(expected));
	}

	[Test]
	public async Task Flow_StartsWithTheAddressField()
	{
		var flow = new AssistConfigFlow();

		var result = await flow.StartAsync(null!, CancellationToken.None);

		Assert.That(result.Kind, Is.EqualTo(ConfigFlowResultKind.Step));
		Assert.That(result.NextStep!.Fields.Select(f => f.Name), Is.EqualTo(new[] { AssistEndpoint.UrlKey }));
	}

	[Test]
	public async Task Flow_StoresAValidAddress()
	{
		var flow = new AssistConfigFlow();

		var result = await flow.SubmitAsync(AssistConfigFlow.StepId,
			new Dictionary<string, object?> { [AssistEndpoint.UrlKey] = "http://127.0.0.1:5000" },
			null!,
			CancellationToken.None);

		Assert.That(result.Kind, Is.EqualTo(ConfigFlowResultKind.Complete));
		Assert.That(result.Values![AssistEndpoint.UrlKey].Value, Is.EqualTo("http://127.0.0.1:5000/"));
	}

	[Test]
	public async Task Flow_RejectsAnInvalidAddress()
	{
		var flow = new AssistConfigFlow();

		var result = await flow.SubmitAsync(AssistConfigFlow.StepId,
			new Dictionary<string, object?> { [AssistEndpoint.UrlKey] = "ftp://x" },
			null!,
			CancellationToken.None);

		Assert.That(result.Kind, Is.EqualTo(ConfigFlowResultKind.Error));
		Assert.That(result.FieldErrors!.Keys, Is.EqualTo(new[] { AssistEndpoint.UrlKey }));
	}
}
