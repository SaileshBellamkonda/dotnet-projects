// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell;

/// <summary>
/// Holds the colour scheme of the shell to the documented tokens, to the variables a scheme of Lumeo sets and to the
/// contrast WCAG 2.2 AA asks for, in both modes.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ShellThemeTests
{
	private const string SECTION_HEADING = "## 7. Default theme of the shell";

	// The variables that each mode of the scheme has to set, so that nothing of Lumeo's own palette shows through. The
	// rating, the progress stripe and the backdrop of an overlay are left to Lumeo, as its schemes leave them.
	private static readonly string[] _colourVariables =
	[
		.. new[]
		{
			"background", "foreground", "card", "card-foreground", "popover", "popover-foreground", "primary", "primary-foreground",
			"secondary", "secondary-foreground", "muted", "muted-foreground", "accent", "accent-foreground", "border", "input", "ring",
			"destructive", "destructive-foreground", "destructive-light", "destructive-text",
			"positive", "positive-foreground", "positive-light", "positive-text",
			"success", "success-foreground", "success-light", "success-text",
			"warning", "warning-foreground", "warning-light", "warning-text",
			"info", "info-foreground", "info-light", "info-text",
			"chart-1", "chart-2", "chart-3", "chart-4", "chart-5",
			"sidebar", "sidebar-foreground", "sidebar-primary", "sidebar-primary-foreground", "sidebar-accent", "sidebar-accent-foreground",
			"sidebar-border", "sidebar-ring",
		}.Select(static name => "--color-" + name),
	];

	// Every variable that a documented token fills; a token can fill more than one.
	private static readonly (string Token, string Variable)[] _slots =
	[
		("primary", "--color-primary"), ("primary", "--color-info"), ("primary", "--color-ring"), ("primary", "--color-sidebar-primary"),
		("on-primary", "--color-primary-foreground"), ("on-primary", "--color-info-foreground"),
		("secondary", "--color-secondary-foreground"),
		("page", "--color-background"),
		("surface", "--color-card"), ("surface", "--color-popover"), ("surface", "--color-sidebar"),
		("text", "--color-foreground"), ("text", "--color-card-foreground"), ("text", "--color-popover-foreground"),
		("muted", "--color-muted-foreground"),
		("hairline", "--color-border"), ("hairline", "--color-sidebar-border"),
		("input-border", "--color-input"),
		("good", "--color-success"), ("on-good", "--color-success-foreground"),
		("warning", "--color-warning"), ("on-warning", "--color-warning-foreground"),
		("critical", "--color-destructive"), ("on-critical", "--color-destructive-foreground"),
		("serious", "--ui-color-serious"),
		("info-text", "--color-info-text"), ("good-text", "--color-success-text"),
		("warning-text", "--color-warning-text"), ("critical-text", "--color-destructive-text"),
		("chart-axis", "--ui-chart-axis"), ("chart-gridline", "--ui-chart-gridline"),
		("chart-lane-0", "--ui-chart-lane-0"), ("chart-lane-1", "--ui-chart-lane-1"), ("chart-lane-2", "--ui-chart-lane-2"),
		("chart-lane-3", "--ui-chart-lane-3"), ("chart-lane-4", "--ui-chart-lane-4"), ("chart-lane-5", "--ui-chart-lane-5"),
		("chart-lane-6", "--ui-chart-lane-6"), ("chart-lane-7", "--ui-chart-lane-7"),
	];

	// Lumeo has no variable for these: it writes one "-text" shade for the text and the icon of a status, the fill of the
	// secondary role is a quiet one under the secondary text, and it derives the hovered fill of a button itself.
	private static readonly string[] _tokensWithoutAVariable = ["on-secondary", "info-icon", "good-icon", "warning-icon", "critical-icon", "good-hover"];

	[Fact]
	public void TheScheme_HasTheDocumentedTokens()
	{
		Dictionary<string, (string Light, string Dark)> documented = DocumentedTokens();
		(Dictionary<string, string> light, Dictionary<string, string> dark) = (Scheme(isDark: false), Scheme(isDark: true));

		foreach ((string token, string variable) in _slots)
		{
			Assert.Equal((token, variable, documented[token]), (token, variable, (light[variable], dark[variable])));
		}

		// A row that nothing is compared with would go unnoticed.
		Assert.Equal(
			documented.Keys.Order(StringComparer.Ordinal),
			_slots.Select(static slot => slot.Token).Concat(_tokensWithoutAVariable).Distinct().Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EachMode_SetsEveryColourOfAScheme(bool isDark)
	{
		Dictionary<string, string> own = Declared(isDark ? IsDarkRule : IsLightRule);

		Assert.Equal(
			_colourVariables.Order(StringComparer.Ordinal),
			own.Keys.Where(static name => name.StartsWith("--color-", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.All(_colourVariables, name => Assert.Matches("^#[0-9a-f]{6}$", own[name]));
	}

	[Theory]
	[InlineData("foreground", "background", 4.5)]
	[InlineData("foreground", "muted", 4.5)]
	[InlineData("card-foreground", "card", 4.5)]
	[InlineData("popover-foreground", "popover", 4.5)]
	[InlineData("accent-foreground", "accent", 4.5)]
	[InlineData("muted-foreground", "background", 4.5)]
	[InlineData("muted-foreground", "card", 4.5)]
	[InlineData("muted-foreground", "muted", 4.5)]
	[InlineData("secondary-foreground", "secondary", 4.5)]
	[InlineData("secondary-foreground", "background", 4.5)]
	[InlineData("secondary-foreground", "card", 4.5)]
	[InlineData("primary", "background", 4.5)]
	[InlineData("primary", "card", 4.5)]
	[InlineData("primary-foreground", "primary", 4.5)]
	[InlineData("info-foreground", "info", 4.5)]
	[InlineData("success-foreground", "success", 4.5)]
	[InlineData("positive-foreground", "positive", 4.5)]
	[InlineData("warning-foreground", "warning", 4.5)]
	[InlineData("destructive-foreground", "destructive", 4.5)]
	[InlineData("info-text", "background", 4.5)]
	[InlineData("info-text", "card", 4.5)]
	[InlineData("info-text", "info-light", 4.5)]
	[InlineData("success-text", "background", 4.5)]
	[InlineData("success-text", "card", 4.5)]
	[InlineData("success-text", "success-light", 4.5)]
	[InlineData("positive-text", "positive-light", 4.5)]
	[InlineData("warning-text", "background", 4.5)]
	[InlineData("warning-text", "card", 4.5)]
	[InlineData("warning-text", "warning-light", 4.5)]
	[InlineData("destructive-text", "background", 4.5)]
	[InlineData("destructive-text", "card", 4.5)]
	[InlineData("destructive-text", "destructive-light", 4.5)]
	[InlineData("sidebar-foreground", "sidebar", 4.5)]
	[InlineData("sidebar-accent-foreground", "sidebar-accent", 4.5)]
	[InlineData("sidebar-primary-foreground", "sidebar-primary", 4.5)]
	[InlineData("input", "background", 3.0)]
	[InlineData("input", "card", 3.0)]
	[InlineData("ring", "background", 3.0)]
	[InlineData("ring", "card", 3.0)]
	public void EveryPairing_HasEnoughContrastInBothModes(string foreground, string background, double minimum)
	{
		foreach (bool isDark in new[] { false, true })
		{
			Dictionary<string, string> scheme = Scheme(isDark);
			double ratio = Contrast(scheme["--color-" + foreground], scheme["--color-" + background]);

			Assert.True(ratio >= minimum, string.Create(CultureInfo.InvariantCulture, $"{(isDark ? "dark" : "light")} {foreground} on {background}: {ratio:F2}:1, below {minimum}:1"));
		}
	}

	[Fact]
	public void TheHoveredDestructiveButton_KeepsItsFill()
		=> Assert.Equal(
			"var(--color-destructive)",
			Declared(static selector => selector == "[data-theme=\"goldbull\"] button.bg-destructive:hover")["background-color"]);

	[Fact]
	public void TheScheme_HasOneColourForEveryLaneOfTheContract()
	{
		Dictionary<string, string> scheme = Scheme(isDark: false);

		Assert.Equal(
			Enumerable.Range(0, UiChartLanes.Count).Select(static lane => string.Create(CultureInfo.InvariantCulture, $"--ui-chart-lane-{lane}")),
			scheme.Keys.Where(static name => name.StartsWith("--ui-chart-lane-", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
	}

	[Fact]
	public void WhatDoesNotDependOnTheScheme_AppliesWithEveryScheme()
	{
		Dictionary<string, string> any = Declared(static selector => selector == ":where(:root)");

		Assert.StartsWith("'JetBrains Mono'", any["--ui-font-mono"], StringComparison.Ordinal);
		// The corners of surfaces follow the radius the user chose.
		Assert.Equal("var(--radius-lg)", any["--ui-radius-surface"]);
		Assert.Contains("--ui-color-serious", any.Keys);
	}

	// Another base colour than slate brings the neutrals of Lumeo, which the rules with the neutrals of slate stand aside for.
	[Fact]
	public void TheNeutrals_StandAsideForAChosenBaseColour()
	{
		Dictionary<string, string> kept = Declared(static selector => selector.Contains("goldbull", StringComparison.Ordinal)
			&& !selector.Contains("data-base-color", StringComparison.Ordinal)
			&& !selector.Contains(':', StringComparison.Ordinal));

		Assert.Contains("--color-primary", kept.Keys);
		Assert.Contains("--color-input", kept.Keys);
		Assert.DoesNotContain("--color-background", kept.Keys);
		Assert.DoesNotContain("--color-muted", kept.Keys);
	}

	/// <summary>Gets what the scheme gives the page of a mode.</summary>
	/// <param name="isDark">Whether the page is dark.</param>
	/// <returns>The variables and their values.</returns>
	internal static Dictionary<string, string> Scheme(bool isDark)
	{
		Dictionary<string, string> values = Declared(static selector => selector == ":where(:root)");

		foreach ((string name, string value) in Declared(IsLightRule))
		{
			values[name] = value;
		}

		if (isDark)
		{
			foreach ((string name, string value) in Declared(IsDarkRule))
			{
				values[name] = value;
			}
		}

		return values;
	}

	/// <summary>Reads a static web asset of the shell or of the kit, without its comments.</summary>
	/// <param name="folder">The folder the build copied it to.</param>
	/// <param name="file">The name of the file.</param>
	/// <returns>The style sheet.</returns>
	internal static string StyleSheet(string folder, string file)
		=> Comment().Replace(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, folder, file)), string.Empty);

	private static bool IsLightRule(string selector)
		=> selector is "[data-theme=\"goldbull\"]" or "[data-theme=\"goldbull\"]:not([data-base-color])";

	private static bool IsDarkRule(string selector) => selector.Contains("goldbull\"].dark", StringComparison.Ordinal);

	// The declarations of the rules whose first selector passes. The scheme has no nested rules.
	private static Dictionary<string, string> Declared(Func<string, bool> selected)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);

		foreach (Match rule in Rule().Matches(StyleSheet("shell-wwwroot", "goldbull-scheme.css")))
		{
			if (!selected(rule.Groups["selectors"].Value.Split(',')[0].Trim()))
			{
				continue;
			}

			foreach (Match declaration in Declaration().Matches(rule.Groups["body"].Value))
			{
				values[declaration.Groups["name"].Value] = declaration.Groups["value"].Value.Trim();
			}
		}

		return values;
	}

	private static Dictionary<string, (string Light, string Dark)> DocumentedTokens()
	{
		string document = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "design-tokens.md"));
		int start = document.IndexOf(SECTION_HEADING, StringComparison.Ordinal);

		Assert.True(start >= 0, $"design-tokens.md has no section '{SECTION_HEADING}'.");

		return TokenRow().Matches(document[start..]).ToDictionary(
			static row => row.Groups["token"].Value,
			static row => (row.Groups["light"].Value, row.Groups["dark"].Value),
			StringComparer.Ordinal);
	}

	// The contrast ratio of WCAG 2, of two colours written as #rrggbb.
	private static double Contrast(string first, string second)
	{
		double one = Luminance(first);
		double other = Luminance(second);

		return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
	}

	private static double Luminance(string colour)
		=> (0.2126 * Linear(colour, 1)) + (0.7152 * Linear(colour, 3)) + (0.0722 * Linear(colour, 5));

	private static double Linear(string colour, int start)
	{
		double value = byte.Parse(colour.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;

		return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
	}

	[GeneratedRegex(@"/\*.*?\*/", RegexOptions.CultureInvariant | RegexOptions.Singleline, 2000)]
	private static partial Regex Comment();

	[GeneratedRegex(@"(?<selectors>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Rule();

	[GeneratedRegex(@"(?<name>[a-z-][a-z0-9-]*)\s*:\s*(?<value>[^;]+);", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Declaration();

	[GeneratedRegex(@"^\| `(?<token>[a-z0-9-]+)` \| `(?<light>#[0-9a-f]{6})` \| `(?<dark>#[0-9a-f]{6})` \|", RegexOptions.CultureInvariant | RegexOptions.Multiline, 2000)]
	private static partial Regex TokenRow();
}
