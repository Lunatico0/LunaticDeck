using System.Text.Json;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeckHost.Application.Ui.Sessions.InProcess;

namespace MacroDeckHost.Tests.UnitTests.Ui.Sessions.InProcess;

[TestFixture]
public class InProcessUiSessionProviderBindTests
{
	[Test]
	public async Task A_bound_session_receives_the_registry_session_id_before_it_starts()
	{
		var session = new BoundSession();
		var provider = new InProcessUiSessionProvider("test-provider",
			new FakeUiProvider(session),
			new FakeUiSessionSink(),
			Serilog.Core.Logger.None);

		await provider.OpenAsync(new UiSessionOpenCommand
			{
				SessionId = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e7f",
				Surface = new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
				UiModelVersion = 1
			},
			CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(session.BoundIds, Is.EqualTo(new[] { "0193b0c0aa0b7c3e8d1f2a3b4c5d6e7f" }));
			Assert.That(session.SubscribedWhenBound, Is.False);
		});

		await provider.DisposeAsync();
	}

	private sealed class FakeUiProvider(IUiSession session) : IUiProvider
	{
		public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } = [];

		public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
		{
			return Task.FromResult<IUiSession?>(session);
		}
	}

	private sealed class FakeUiSessionSink : IUiSessionSink
	{
		public UiSessionIngestResult PublishSnapshot(string providerId, string sessionId, UiRawJson tree)
		{
			return UiSessionIngestResult.Accept();
		}

		public UiSessionIngestResult PublishPatch(string providerId, string sessionId, UiRawJson patch)
		{
			return UiSessionIngestResult.Accept();
		}

		public void PublishFault(string providerId, string sessionId, string code, string? message)
		{
		}

		public void PublishReload(string providerId, string sessionId)
		{
		}

		public UiSessionIngestResult PublishParameterValues(
			string providerId,
			string sessionId,
			IReadOnlyDictionary<string, JsonElement> values)
		{
			return UiSessionIngestResult.Accept();
		}
	}

	private sealed class BoundSession : IUiSession, IHostUiSessionBound
	{
		private EventHandler? _changed;

		public List<string> BoundIds { get; } = [];

		public bool? SubscribedWhenBound { get; private set; }

		public event EventHandler? Changed
		{
			add => _changed += value;
			remove => _changed -= value;
		}

#pragma warning disable CS0067 // Required by IUiSession; this fake never raises it.
		public event EventHandler<UiSessionFaultedEventArgs>? Faulted;
#pragma warning restore CS0067

		public void BindHostUiSession(string sessionId)
		{
			SubscribedWhenBound = _changed is not null;
			BoundIds.Add(sessionId);
		}

		public UiTree BuildTree()
		{
			return new UiTree
			{
				Root = new UiNode { Id = "root", Type = "stack" },
				Revision = 0,
				Surface = new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared }
			};
		}

		public IReadOnlyList<UiPatch> DrainPatches()
		{
			return [];
		}

		public void Dispatch(UiEvent uiEvent)
		{
		}

		public ValueTask DisposeAsync()
		{
			return ValueTask.CompletedTask;
		}
	}
}
