// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Ui.CustomHost.Selenium;

/// <summary>
/// The role colours of the colour scheme of the sample carry their contrast text: on the colour itself and on the thinned
/// colour that Lumeo shows while a filled button is hovered. No browser is involved: the colours are read from the style
/// sheet of the sample.
/// </summary>
[Collection(nameof(CustomHostCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class HostThemeTests
{
	// The contrast WCAG 2.2 AA asks for text.
	private const double TEXT_CONTRAST = 4.5;

	// The role colours hold in both modes. A hovered button lets the page through, and the pale page of the host is the one
	// that lowers the contrast of white text; the dark page of Lumeo only raises it.
	[Theory]
	[InlineData("primary", 0.9)]
	[InlineData("secondary", 0.8)]
	[InlineData("info", 0.9)]
	[InlineData("success", 0.9)]
	[InlineData("warning", 0.9)]
	[InlineData("destructive", 0.9)]
	public void EveryRole_CarriesItsContrastText_AtRestAndHovered(string role, double hoveredOpacity)
	{
		Dictionary<string, string> roles = Variables("[data-theme=\"northwind\"]");
		Rgb page = Parse(Variables("[data-theme=\"northwind\"]:not(.dark)")["--color-background"]);
		Rgb colour = Parse(roles[$"--color-{role}"]);
		Rgb text = Parse(roles[$"--color-{role}-foreground"]);
		List<string> failures = [];

		Check(failures, $"{role} at rest", text, colour);
		Check(failures, $"{role} hovered", text, Over(colour, page, hoveredOpacity));

		Assert.True(failures.Count == 0, string.Join("; ", failures) + string.Create(CultureInfo.InvariantCulture, $", below {TEXT_CONTRAST}:1"));
	}

	// The custom properties of the rule with exactly this selector.
	private static Dictionary<string, string> Variables(string selector)
	{
		string sheet = Comment().Replace(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "host-wwwroot", "host.css")), string.Empty);
		Match rule = Rule().Matches(sheet).Single(match => string.Equals(match.Groups["selector"].Value.Trim(), selector, StringComparison.Ordinal));

		return Declaration().Matches(rule.Groups["body"].Value)
			.ToDictionary(static match => match.Groups["name"].Value, static match => match.Groups["value"].Value.Trim(), StringComparer.Ordinal);
	}

	private static void Check(List<string> failures, string what, Rgb text, Rgb background)
	{
		double ratio = Contrast(text, background);

		if (ratio < TEXT_CONTRAST)
		{
			failures.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: {text} on {background} is {ratio:F2}:1"));
		}
	}

	private static Rgb Parse(string hex)
		=> new(
			byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
			byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
			byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

	private static Rgb Over(Rgb colour, Rgb page, double opacity)
	{
		byte Mix(byte top, byte bottom) => (byte)Math.Round((opacity * top) + ((1 - opacity) * bottom));

		return new(Mix(colour.R, page.R), Mix(colour.G, page.G), Mix(colour.B, page.B));
	}

	// The contrast ratio of WCAG 2: the helper of the shell's tests, which are another assembly's and keep theirs internal.
	private static double Contrast(Rgb first, Rgb second)
	{
		double one = Luminance(first);
		double other = Luminance(second);

		return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
	}

	private static double Luminance(Rgb colour)
		=> (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));

	private static double Linear(byte channel)
	{
		double value = channel / 255.0;

		return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
	}

	[GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline, 1000)]
	private static partial Regex Comment();

	[GeneratedRegex(@"(?<selector>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.ExplicitCapture, 1000)]
	private static partial Regex Rule();

	[GeneratedRegex(@"(?<name>--[a-z0-9-]+)\s*:\s*(?<value>[^;]+);", RegexOptions.ExplicitCapture, 1000)]
	private static partial Regex Declaration();

	private readonly record struct Rgb(byte R, byte G, byte B)
	{
		public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{R:x2}{G:x2}{B:x2}");
	}
}
