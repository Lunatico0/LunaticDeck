using MacroDeckHost.Application.Events;
using MacroDeckHost.Application.Icons;
using MacroDeckHost.Application.Icons.Ownership;
using MacroDeckHost.Application.Ui.Handlers;
using MacroDeckHost.Application.Ui.Transport.Messages.Icons;
using MacroDeckHost.Domain.Entities;
using MacroDeckHost.Domain.Enums;

namespace MacroDeckHost.Tests.UnitTests.Icons;

/// <summary>Icon pack ownership: removal is routed through the owning provider, refused for a provider
/// that forbids it, and a pack stamped with a source that has no live owner is treated as user created.</summary>
[TestFixture]
internal sealed class IconPackOwnershipTests
{
	private IconTestHarness _harness = null!;

	[SetUp]
	public void SetUp()
	{
		_harness = new IconTestHarness();
	}

	[TearDown]
	public void TearDown()
	{
		_harness.Dispose();
	}

	private IconPackService CreateService(params IIconPackOwner[] owners)
	{
		return new IconPackService(_harness.Cache,
			_harness.BatchTracker,
			_harness.Storage,
			_harness.Mediator,
			new IconPackOwnerRegistry(owners),
			_harness.Logger);
	}

	[TestCase(IconPackSourceType.User)]
	[TestCase(IconPackSourceType.StreamDeckImport)]
	[TestCase(IconPackSourceType.TouchPortalImport)]
	[TestCase(IconPackSourceType.MacroDeckImport)]
	public async Task User_created_and_imported_packs_stay_directly_deletable(IconPackSourceType sourceType)
	{
		var pack = await _harness.CreatePack("Local Pack");
		pack.SourceType = sourceType;
		await _harness.Cache.AddOrUpdatePack(pack);
		var service = CreateService();

		var result = await service.Delete(pack.Id);

		Assert.Multiple(() =>
		{
			Assert.That(result.Success, Is.True);
			Assert.That(_harness.Cache.GetPackById(pack.Id), Is.Null);
		});
	}

	[Test]
	public async Task Default_and_read_only_protections_keep_their_own_error_and_are_not_shadowed_by_ownership()
	{
		var defaultPack = await _harness.CreatePack("Imported Icons", true);
		var readOnlyPack = await _harness.CreatePack("Bundled Pack", isReadOnly: true);
		var service = CreateService();

		var defaultResult = await service.Delete(defaultPack.Id);
		var readOnlyResult = await service.Delete(readOnlyPack.Id);

		Assert.Multiple(() =>
		{
			Assert.That(defaultResult.Success, Is.False);
			Assert.That(defaultResult.Error, Is.EqualTo(IconPackError.DefaultPackProtected));
			Assert.That(readOnlyResult.Success, Is.False);
			Assert.That(readOnlyResult.Error, Is.EqualTo(IconPackError.ReadOnly));
			Assert.That(_harness.Cache.GetPackById(defaultPack.Id), Is.Not.Null);
			Assert.That(_harness.Cache.GetPackById(readOnlyPack.Id), Is.Not.Null);
		});
	}

	[Test]
	public async Task A_provider_that_forbids_removal_refuses_observably()
	{
		var pack = await _harness.CreatePack("Plugin Pack");
		var forbidding = new TestIconPackOwner(false);
		var service = CreateService(forbidding);

		var result = await service.Delete(pack.Id);

		Assert.Multiple(() =>
		{
			Assert.That(result.Success, Is.False);
			Assert.That(result.Error, Is.EqualTo(IconPackError.OwnedBySource));
			Assert.That(_harness.Cache.GetPackById(pack.Id), Is.Not.Null);
			Assert.That(_harness.Mediator.Published.OfType<IconPackDeletedNotification>(), Is.Empty);
		});
	}

	// Goes through the actual wire handler so the DTO values pinned here, not just the descriptor the
	// registry hands back, are what a client receives.
	[Test]
	public async Task GetIconPacks_reports_owner_kind_and_delete_policy_per_pack()
	{
		var userPack = await _harness.CreatePack("User Pack");
		var defaultPack = await _harness.CreatePack("Imported Icons", true);
		var forbiddenPack = await _harness.CreatePack("Plugin Pack");
		var forbidding = new TestIconPackOwner(false, forbiddenPack.Id);
		var registry = new IconPackOwnerRegistry([forbidding]);
		var handler = new GetIconPacksRequestMessageHandler(_harness.Cache, registry);

		var response = await handler.Handle(new GetIconPacksRequest(), CancellationToken.None);

		var userDto = response.Packs.Single(p => p.Id == userPack.Id.ToString());
		var defaultDto = response.Packs.Single(p => p.Id == defaultPack.Id.ToString());
		var forbiddenDto = response.Packs.Single(p => p.Id == forbiddenPack.Id.ToString());

		Assert.Multiple(() =>
		{
			Assert.That(userDto.StorePackageId, Is.Null);
			Assert.That(userDto.OwnerKind, Is.EqualTo("User"));
			Assert.That(userDto.CanDelete, Is.True);
			Assert.That(userDto.IsReadOnly, Is.False);
			Assert.That(defaultDto.OwnerKind, Is.EqualTo("User"));
			Assert.That(defaultDto.CanDelete, Is.True);
			Assert.That(forbiddenDto.OwnerKind, Is.EqualTo("Plugin"));
			Assert.That(forbiddenDto.CanDelete, Is.False);
		});
	}

	[Test]
	public async Task A_pack_stamped_ExtensionStore_with_no_owner_is_reported_and_deletable_as_user_created()
	{
		var pack = await _harness.CreatePack("Orphan Stamp");
		pack.SourceType = IconPackSourceType.ExtensionStore;
		pack.SourceId = "com.acme.orphan-stamp";
		await _harness.Cache.AddOrUpdatePack(pack);
		var registry = new IconPackOwnerRegistry([]);
		var service = CreateService();

		var descriptor = registry.Describe(pack);
		var result = await service.Delete(pack.Id);

		Assert.Multiple(() =>
		{
			Assert.That(descriptor.Kind, Is.EqualTo(IconPackOwnerKind.User));
			Assert.That(descriptor.CanRemove, Is.True);
			Assert.That(result.Success, Is.True);
			Assert.That(_harness.Cache.GetPackById(pack.Id), Is.Null);
		});
	}

	[Test]
	public async Task A_pack_stamped_ExtensionStore_with_no_owner_stays_editable()
	{
		var pack = await _harness.CreatePack("Orphan Stamp");
		pack.SourceType = IconPackSourceType.ExtensionStore;
		pack.SourceId = "com.acme.orphan-stamp";
		await _harness.Cache.AddOrUpdatePack(pack);
		var icon = await _harness.AddReadyIcon(pack.Id, "home", [1, 2, 3]);

		var update = await CreateService().Update(pack.Id, "Renamed", null, null, null);
		var rename = await CreateIconService().Rename(icon.Id, "renamed");

		Assert.Multiple(() =>
		{
			Assert.That(update.Success, Is.True);
			Assert.That(rename.Success, Is.True);
		});
	}

	private IconService CreateIconService(params IIconPackOwner[] owners)
	{
		return new IconService(_harness.Cache,
			_harness.Storage,
			_harness.FallbackStore,
			_harness.VariantDeriver,
			_harness.Coalescer,
			_harness.Mediator,
			new IconPackOwnerRegistry(owners));
	}

	private sealed class TestIconPackOwner : IIconPackOwner
	{
		private readonly bool _canRemove;
		private readonly Guid? _ownedPackId;

		public TestIconPackOwner(bool canRemove, Guid? ownedPackId = null)
		{
			_canRemove = canRemove;
			_ownedPackId = ownedPackId;
		}

		public bool Owns(IconPackEntity pack)
		{
			return _ownedPackId is null || _ownedPackId == pack.Id;
		}

		public IconPackOwnerDescriptor Describe(IconPackEntity pack)
		{
			return new IconPackOwnerDescriptor(IconPackOwnerKind.Plugin, _canRemove);
		}

		public Task Release(IconPackEntity pack)
		{
			return Task.CompletedTask;
		}
	}
}
