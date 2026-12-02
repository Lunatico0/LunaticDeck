using MacroDeckHost.Application.Plugins.Capabilities;
using MacroDeckHost.Application.Secrets.Approvals;
using MacroDeckHost.Infrastructure.Persistence;
using MacroDeckHost.Infrastructure.Plugins;
using MacroDeckHost.Infrastructure.Secrets;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.Persistence;

[TestFixture]
public class UnreadableStoreFileTests
{
	private const string Damaged = "{ this is not json";

	private TestPaths _paths = null!;
	private ILogger _logger = null!;

	[SetUp]
	public void SetUp()
	{
		_paths = new TestPaths();
		_paths.EnsureDirectoriesExist();
		_logger = Log.Logger;
	}

	[TearDown]
	public void TearDown()
	{
		_paths.Cleanup();
	}

	[Test]
	public async Task Changing_one_plugin_keeps_an_unreadable_runtime_state_file_intact()
	{
		var path = Damage(Path.Combine(_paths.ConfigDirectory, "plugin-runtime.json"));
		var store = new PluginRuntimeStateStore(_paths, _logger);

		await store.Save("one", false);
		await store.Save("two", true);
		await store.Remove("one");

		AssertUntouched(path);
	}

	[Test]
	public void Cloning_a_secret_keeps_an_unreadable_lineage_intact_and_still_resolves_it_for_the_session()
	{
		var path = Damage(Path.Combine(_paths.DataDirectory, SecretLineageIndex.FileName));
		var lineage = new SecretLineageIndex(_paths, _logger);
		var source = Guid.NewGuid();
		var clone = Guid.NewGuid();

		lineage.RecordClone(source, clone);
		lineage.RecordClone(clone, Guid.NewGuid());

		Assert.That(lineage.Root(clone), Is.EqualTo(source));
		AssertUntouched(path);
	}

	[Test]
	public void Approving_a_flow_keeps_an_unreadable_approval_partition_intact()
	{
		var partitionId = Guid.NewGuid();
		var path = Damage(Path.Combine(_paths.ProfilesDirectory,
			JsonSecretApprovalFiles.DirectoryName,
			partitionId + ".json"));
		var files = new JsonSecretApprovalFiles(_paths, _logger);

		Assert.That(files.LoadAll(SecretApprovalGroup.Profiles).Single().Unreadable, Is.True);

		files.Save(SecretApprovalGroup.Profiles,
			partitionId,
			new SecretApprovalPartition
			{
				Owners = { [Guid.NewGuid()] = new Dictionary<string, SecretApprovalKey>() }
			});
		files.Save(SecretApprovalGroup.Profiles, partitionId, new SecretApprovalPartition());

		AssertUntouched(path);
	}

	[Test]
	public async Task A_plugin_registering_keeps_an_unreadable_capability_snapshot_file_intact()
	{
		var path = Path.Combine(_paths.ConfigDirectory, "plugin-capability-snapshots.json");
		File.WriteAllText(path, Damaged);
		using var store = new RemotePluginSnapshotStore(_paths, _logger);

		await store.SaveAsync(RemotePluginCapabilitySnapshot.Empty("one"));
		await store.RemoveAsync("one");

		Assert.That(File.ReadAllText(path), Is.EqualTo(Damaged));
	}

	private static string Damage(string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, Damaged);
		File.WriteAllText(path + DurableJsonFile.BackupSuffix, Damaged);
		return path;
	}

	private static void AssertUntouched(string path)
	{
		Assert.Multiple(() =>
		{
			Assert.That(File.ReadAllText(path), Is.EqualTo(Damaged));
			Assert.That(File.ReadAllText(path + DurableJsonFile.BackupSuffix), Is.EqualTo(Damaged));
		});
	}
}
