namespace MacroDeckHost.Tests.UnitTests.Connect;

/// <summary>Polling helper kept for the Store tests, which are removed in the next step.</summary>
internal static class ConnectTestHarness
{
	public static Task WaitUntil(Func<Task<bool>> condition, string because)
	{
		return WaitUntilCore(condition, because);
	}

	public static Task WaitUntil(Func<bool> condition, string because)
	{
		return WaitUntilCore(() => Task.FromResult(condition()), because);
	}

	private static async Task WaitUntilCore(Func<Task<bool>> condition, string because)
	{
		var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
		while (DateTime.UtcNow < deadline)
		{
			if (await condition())
			{
				return;
			}

			await Task.Delay(10);
		}

		Assert.Fail(because);
	}
}
