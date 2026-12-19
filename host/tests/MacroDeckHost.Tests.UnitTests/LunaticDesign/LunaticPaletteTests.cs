using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticDesign;

public partial class LunaticPaletteTests
{
	private const string TokensFile = "lunatic/design/tokens/lunatic-console.tokens.css";

	private static readonly string[] _lunaticFolders = ["LunaticAssist", "LunaticBattery"];

	[Test]
	public void EveryColor_MatchesItsToken()
	{
		var tokens = ReadTokens();

		Assert.Multiple(() =>
		{
			foreach (var (token, value) in LunaticPalette.Colors)
			{
				Assert.That(tokens, Contains.Key(token), $"{token} is not in {TokensFile}");
				if (tokens.TryGetValue(token, out var css))
				{
					Assert.That(value, Is.EqualTo(css).IgnoreCase, token);
				}
			}
		});
	}

	[Test]
	public void TheBrandTokens_ArePartOfThePalette()
	{
		Assert.Multiple(() =>
		{
			Assert.That(LunaticPalette.Colors["--brand"], Is.EqualTo(LunaticPalette.Brand));
			Assert.That(LunaticPalette.Colors["--brand-ink"], Is.EqualTo(LunaticPalette.BrandInk));
			Assert.That(LunaticPalette.Colors["--on-brand"], Is.EqualTo(LunaticPalette.OnBrand));
		});
	}

	[Test]
	public void EveryOpacity_MatchesItsToken()
	{
		var tokens = ReadTokens();

		Assert.Multiple(() =>
		{
			foreach (var (token, value) in LunaticPalette.Opacities)
			{
				Assert.That(tokens, Contains.Key(token), $"{token} is not in {TokensFile}");
				if (tokens.TryGetValue(token, out var css))
				{
					Assert.That(value, Is.EqualTo(double.Parse(css, CultureInfo.InvariantCulture)), token);
				}
			}
		});
	}

	[Test]
	public void EveryRadius_MatchesItsToken()
	{
		var tokens = ReadTokens();

		Assert.Multiple(() =>
		{
			Assert.That(LunaticPalette.Radii, Contains.Key("--radius-pill"));
			foreach (var (token, value) in LunaticPalette.Radii)
			{
				Assert.That(tokens, Contains.Key(token), $"{token} is not in {TokensFile}");
				if (tokens.TryGetValue(token, out var css))
				{
					Assert.That(value, Is.EqualTo(double.Parse(css.Replace("px", string.Empty), CultureInfo.InvariantCulture)), token);
				}
			}
		});
	}

	[Test]
	public void EveryConstant_IsListedWithItsToken()
	{
		var constants = typeof(LunaticPalette)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(field => field.IsLiteral)
			.Select(field => field.GetRawConstantValue())
			.ToList();

		Assert.That(constants,
			Is.EquivalentTo(LunaticPalette.Colors.Values.Cast<object>().Concat(
				LunaticPalette.Opacities.Values.Cast<object>()).Concat(
				LunaticPalette.Radii.Values.Cast<object>())));
	}

	[Test]
	public void NoHexColor_LivesOutsideThePalette()
	{
		var src = Path.Combine(FindRepoRoot(), "host", "src");
		var integrations = Path.Combine(src, "MacroDeckHost.Integrations");
		var restScreen = Path.Combine(src, "MacroDeckHost.Widgets", "ScreenSavers");
		var strays = _lunaticFolders
			.Select(folder => Path.Combine(integrations, folder))
			.Where(Directory.Exists)
			.SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
			.Concat(Directory.EnumerateFiles(restScreen, "LunaticRest*.cs"))
			.Concat(Directory.EnumerateFiles(Path.Combine(src, "MacroDeckHost.LunaticDesign"), "*.cs", SearchOption.AllDirectories)
				.Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
			.Where(path => Path.GetFileName(path) != "LunaticPalette.cs")
			.Where(path => HexColor().IsMatch(File.ReadAllText(path)))
			.Select(path => Path.GetRelativePath(src, path))
			.ToList();

		Assert.That(strays, Is.Empty);
	}

	private static Dictionary<string, string> ReadTokens()
	{
		var css = File.ReadAllText(Path.Combine(FindRepoRoot(), TokensFile));
		return TokenLine().Matches(css)
			.ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value.Trim(), StringComparer.Ordinal);
	}

	private static string FindRepoRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null)
		{
			if (Directory.Exists(Path.Combine(directory.FullName, "lunatic")))
			{
				return directory.FullName;
			}

			directory = directory.Parent;
		}

		throw new InvalidOperationException("Could not find the lunatic/ folder above the test output.");
	}

	[GeneratedRegex(@"(--[\w-]+)\s*:\s*([^;]+);")]
	private static partial Regex TokenLine();

	[GeneratedRegex(@"#[0-9a-fA-F]{6}\b")]
	private static partial Regex HexColor();
}
