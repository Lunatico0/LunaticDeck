using System.Text;
using System.Text.RegularExpressions;
using MacroDeckHost.Application.Icons.Included;
using MacroDeckHost.Infrastructure.IconPacks;

namespace MacroDeckHost.Tests.UnitTests.Icons;

[TestFixture]
internal sealed partial class IncludedIconPackTests
{
	private const string SearchTermsFile =
		"ui/angular/projects/desktop-ui/src/app/components/icon-picker-dialog/included-icon-search-terms.ts";

	// The id the pack gave "headphones" before it grew; stored buttons point at it, so it must never change.
	private static readonly Guid _headphonesId = new("b641fe05-00eb-570e-9d66-8a2bba74ec30");

	[Test]
	public void The_pack_holds_a_curated_set_of_about_two_hundred_and_eighty_icons()
	{
		Assert.That(IncludedIconPack.Names.Count, Is.InRange(270, 290));
	}

	[Test]
	public void Names_are_unique_lowercase_kebab_case()
	{
		Assert.Multiple(() =>
		{
			Assert.That(IncludedIconPack.Names, Is.Unique);
			Assert.That(IncludedIconPack.Names, Has.All.Matches(@"^[a-z0-9]+(-[a-z0-9]+)*$"));
		});
	}

	[Test]
	public void Every_name_is_an_embedded_icon_and_ids_are_unique_and_stable()
	{
		var assets = new EmbeddedIncludedIconAssets().Load();
		var ids = IncludedIconPack.Names.Select(IncludedIconPack.IconId).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(assets.Select(a => a.Name), Is.EqualTo(IncludedIconPack.Names));
			Assert.That(assets, Has.All.Matches<IncludedIconAsset>(a => a.Content.Length > 0));
			Assert.That(ids, Is.Unique);
			Assert.That(IncludedIconPack.IconId("headphones"), Is.EqualTo(_headphonesId));
		});
	}

	[Test]
	public void Every_icon_uses_the_pack_stroke_and_carries_no_size_or_class()
	{
		var assets = new EmbeddedIncludedIconAssets().Load();

		foreach (var asset in assets)
		{
			var svg = Encoding.UTF8.GetString(asset.Content);
			Assert.Multiple(() =>
			{
				Assert.That(svg, Does.Contain("stroke=\"#8e8e93\""), asset.Name);
				Assert.That(svg, Does.Contain("viewBox=\"0 0 24 24\""), asset.Name);
				Assert.That(svg, Does.Not.Contain("class="), asset.Name);
				Assert.That(svg, Does.Not.Contain("width=\"24\""), asset.Name);
				Assert.That(svg, Does.Not.Contain("<!--"), asset.Name);
			});
		}
	}

	[Test]
	public void The_editor_search_terms_cover_exactly_the_included_names()
	{
		var text = File.ReadAllText(Path.Combine(FindRepoRoot(), SearchTermsFile));
		var keys = Key().Matches(text).Select(m => m.Groups[1].Value).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(keys, Is.Unique);
			Assert.That(keys, Is.EquivalentTo(IncludedIconPack.Names));
		});
	}

	private static string FindRepoRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, SearchTermsFile)))
			{
				return directory.FullName;
			}

			directory = directory.Parent;
		}

		throw new InvalidOperationException("Could not find the repository root above the test output.");
	}

	[GeneratedRegex(@"^  '([a-z0-9-]+)':", RegexOptions.Multiline)]
	private static partial Regex Key();
}
