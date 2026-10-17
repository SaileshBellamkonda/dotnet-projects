// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell;

/// <summary>
/// Holds the style sheets of the shell and of the component kit to the colour scheme they are used with: they take their
/// colours from variables, and every variable of the theming contract that they read is one the scheme sets.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ShellStyleSheetTests
{
	private static readonly string _kit = ShellThemeTests.StyleSheet("ui-wwwroot", "ui.css");
	private static readonly string _shell = ShellThemeTests.StyleSheet("shell-wwwroot", "shell.css");

	[Fact]
	public void TheShell_NamesNoColourOfItsOwn()
		=> Assert.DoesNotMatch(ColourValue(), _shell);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EveryPropertyOfTheContractThatTheStyleSheetsRead_IsSetByTheScheme(bool isDark)
	{
		Dictionary<string, string> scheme = ShellThemeTests.Scheme(isDark);
		string[] read = [.. Variables(_kit + _shell).Where(static name => name.StartsWith("--ui-", StringComparison.Ordinal))];

		Assert.NotEmpty(read);
		Assert.DoesNotContain(read, name => !scheme.ContainsKey(name));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EveryColourThatTheStyleSheetsRead_IsSetByTheSchemeOrLeftToLumeo(bool isDark)
	{
		Dictionary<string, string> scheme = ShellThemeTests.Scheme(isDark);
		string[] read = [.. Variables(_kit + _shell).Where(static name => name.StartsWith("--color-", StringComparison.Ordinal))];

		Assert.NotEmpty(read);
		Assert.DoesNotContain(read, name => name != "--color-overlay-backdrop" && !scheme.ContainsKey(name));
	}

	[Fact]
	public void ThePage_TakesItsColoursFromTheSchemeAndItsFontFromTheShell()
	{
		Assert.Contains("background-color: var(--color-background);", _shell, StringComparison.Ordinal);
		Assert.Contains("color: var(--color-foreground);", _shell, StringComparison.Ordinal);
		Assert.Contains("font-family: Inter,", _shell, StringComparison.Ordinal);
	}

	private static IEnumerable<string> Variables(string styleSheet)
		=> VariableReference().Matches(styleSheet).Select(static match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal);

	[GeneratedRegex(@"var\(\s*(?<name>--[a-z0-9-]+)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex VariableReference();

	[GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b(?![^{}]*\{)|\b(rgb|rgba|hsl|hsla|oklch|oklab)\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ColourValue();
}
