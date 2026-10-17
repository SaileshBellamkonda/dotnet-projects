// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell;

/// <summary>
/// Holds the font rules of the shell's local font style sheet to the files the package serves and to the families the
/// style sheets of the shell name.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ShellFontTests
{
	// The static web assets of the shell, copied beside the tests.
	private static readonly string _assets = Path.Combine(AppContext.BaseDirectory, "shell-wwwroot");

	[Fact]
	public void EveryFontFace_PointsAtAFileOfThePackage()
	{
		List<string> faces = FontFaces();

		Assert.NotEmpty(faces);
		Assert.All(faces, static face =>
		{
			// The style sheet is at the root of the assets, so a relative address resolves from there and stays below the
			// folder of the package, behind a path base too.
			string address = Assert.Single(Address().Matches(face)).Groups["address"].Value;

			Assert.StartsWith("fonts/", address, StringComparison.Ordinal);
			Assert.True(File.Exists(Path.Combine(_assets, address)), $"fonts.css names '{address}', which is not a file of the package.");
		});
	}

	[Fact]
	public void EveryFontFace_ShowsTextWhileItsFileLoads()
		=> Assert.All(FontFaces(), static face => Assert.Contains("font-display: swap;", face, StringComparison.Ordinal));

	[Fact]
	public void TheDeclaredFamilies_AreTheFirstChoicesOfTheShell()
	{
		string sans = PageFamily().Match(ShellThemeTests.StyleSheet("shell-wwwroot", "shell.css")).Groups["family"].Value;
		string mono = ShellThemeTests.Scheme(isDark: false)["--ui-font-mono"].Split(',')[0].Trim('\'');

		string[] declared = [.. FontFaces().Select(static face => Family().Match(face).Groups["family"].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		string[] expected = [sans, mono];
		Assert.Equal(expected.Order(StringComparer.Ordinal), declared);
	}

	[Fact]
	public void EveryFontFile_HasTheLicenceOfItsFamilyBesideIt()
	{
		string[] fonts = Directory.GetFiles(_assets, "*.woff2", SearchOption.AllDirectories);

		Assert.NotEmpty(fonts);
		Assert.All(fonts, static font => Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(font)!, "OFL.txt")), $"'{font}' has no OFL.txt beside it."));
	}

	// Declared there, a face of the package would be fetched although the font service serves the family.
	[Fact]
	public void TheStyleSheetOfTheShell_DeclaresNoFont()
		=> Assert.DoesNotContain("@font-face", File.ReadAllText(Path.Combine(_assets, "shell.css")), StringComparison.Ordinal);

	[Fact]
	public void NoStyleSheetOrScriptOfThePackage_NamesGoogle()
	{
		// The address of the font service is in the markup only, so that switching the service off leaves none.
		string[] files = [.. Directory.GetFiles(_assets, "*.css"), .. Directory.GetFiles(_assets, "*.js")];

		Assert.Contains(files, static file => file.EndsWith("fonts.js", StringComparison.Ordinal));
		Assert.All(files, static file =>
		{
			string content = File.ReadAllText(file);

			Assert.DoesNotContain("googleapis", content, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("gstatic", content, StringComparison.OrdinalIgnoreCase);
		});
	}

	private static List<string> FontFaces()
		=> [.. FontFace().Matches(File.ReadAllText(Path.Combine(_assets, "fonts.css"))).Select(static match => match.Groups["body"].Value)];

	[GeneratedRegex(@"@font-face\s*\{(?<body>[^}]*)\}", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FontFace();

	[GeneratedRegex(@"url\(""(?<address>[^""]+)""\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Address();

	[GeneratedRegex(@"font-family:\s*""(?<family>[^""]+)"";", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Family();

	[GeneratedRegex(@":root\s*\{\s*font-family:\s*(?<family>[^,;]+),", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PageFamily();
}
