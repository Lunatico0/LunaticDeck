using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Application.Ui.Sessions;

namespace MacroDeckHost.Tests.UnitTests.Ui.Sessions;

[TestFixture]
public class UiSessionRegistryAttachedConnectionsTests
{
	private const string Device = "device-1";
	private const string FirstSession = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e11";
	private const string SecondSession = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e12";

	private UiSessionRegistry _registry = null!;

	[SetUp]
	public void SetUp()
	{
		_registry = new UiSessionRegistry(TimeProvider.System);
		Create(FirstSession);
		Create(SecondSession);
	}

	[TearDown]
	public void TearDown()
	{
		_registry.Dispose();
	}

	[Test]
	public void With_no_attachment_no_connection_is_listed()
	{
		Assert.That(_registry.AttachedConnectionIds(), Is.Empty);
	}

	[Test]
	public void A_connection_attached_to_two_sessions_is_listed_once()
	{
		_registry.Attach(FirstSession, "conn-1", Device);
		_registry.Attach(SecondSession, "conn-1", Device);
		_registry.Attach(SecondSession, "conn-2", Device);

		Assert.That(_registry.AttachedConnectionIds(), Is.EquivalentTo(new[] { "conn-1", "conn-2" }));
	}

	[Test]
	public void A_detached_connection_and_a_closed_session_are_not_listed()
	{
		_registry.Attach(FirstSession, "conn-1", Device);
		_registry.Attach(SecondSession, "conn-2", Device);

		_registry.Detach(FirstSession, "conn-1");
		_registry.TryClose(SecondSession, "closed");

		Assert.That(_registry.AttachedConnectionIds(), Is.Empty);
	}

	private void Create(string sessionId)
	{
		var outcome = _registry.Create(sessionId,
			"provider-widget",
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
			Device);

		Assert.That(outcome.Accepted, Is.True);
	}
}
