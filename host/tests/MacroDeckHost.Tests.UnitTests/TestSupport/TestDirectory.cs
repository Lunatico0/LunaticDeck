// ReSharper disable CheckNamespace

using Microsoft.Data.Sqlite;

namespace MacroDeckHost.Tests.UnitTests.TestSupport;

/// <summary>
/// Deletes a test data directory that may still hold a SQLite database.
/// </summary>
/// <remarks>
/// Pooled SQLite connections keep database.db open, and on Windows an open file blocks the delete. Clearing
/// the pools releases them, but a host that has just stopped can still be finishing a background write, so
/// the delete is retried briefly before the error surfaces.
/// </remarks>
internal static class TestDirectory
{
	private const int Attempts = 20;

	private static readonly TimeSpan _delay = TimeSpan.FromMilliseconds(100);

	public static void Delete(string path)
	{
		for (var attempt = 1; ; attempt++)
		{
			if (!Directory.Exists(path))
			{
				return;
			}

			SqliteConnection.ClearAllPools();
			try
			{
				Directory.Delete(path, true);
				return;
			}
			catch (Exception exception) when (attempt < Attempts
				&& exception is IOException or UnauthorizedAccessException)
			{
				Thread.Sleep(_delay);
			}
		}
	}
}
