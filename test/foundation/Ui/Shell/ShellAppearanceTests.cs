// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the appearance of a user: what is left of a stored one after checking it against what the host offers, its JSON
/// form, and the options a host can set.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellAppearanceTests
{
	[Fact]
	public void ByDefault_TheShellsOwnSchemeApplies_AmongEverythingItOffers()
	{
		ShellAppearanceOptions options = new UiShellOptions().Appearance;

		Assert.Equal(new ShellAppearance(ShellColorMode.System, "goldbull", "default", "slate", 0.5m), options.Default);
		Assert.Equal([ShellColorMode.System, ShellColorMode.Light, ShellColorMode.Dark], options.Modes);
		Assert.Equal(["goldbull", "zinc", "blue", "green", "rose", "orange", "violet", "amber", "teal"], options.Schemes);
		Assert.Equal(["default", "new-york"], options.Styles);
		Assert.Equal(["slate", "gray", "zinc", "neutral", "stone"], options.BaseColors);
		Assert.Equal([0m, 0.3m, 0.5m, 0.75m, 1m], options.Radii);
	}

	[Fact]
	public void AllowedValues_AreKept()
	{
		ShellAppearance chosen = new(ShellColorMode.Dark, "blue", "new-york", "stone", 1m);

		Assert.Equal(chosen, chosen.Sanitize(new ShellAppearanceOptions()));
	}

	[Fact]
	public void EachValueTheHostDoesNotOffer_IsReplacedByTheDefaultOfIt()
	{
		ShellAppearanceOptions options = new()
		{
			Modes = [ShellColorMode.Light],
			Schemes = ["goldbull", "blue"],
			Default = new(ShellColorMode.Light, "blue", "default", "slate", 0.5m),
		};

		Assert.Equal(
			new ShellAppearance(ShellColorMode.Light, "blue", "new-york", "slate", 1m),
			new ShellAppearance(ShellColorMode.Dark, "rose", "new-york", "sand", 1.0m).Sanitize(options));
		Assert.Equal(options.Default, new ShellAppearance((ShellColorMode)99, null!, null!, null!, 9999m).Sanitize(options));
	}

	[Theory]
	[InlineData("\"><script>alert(1)</script>")]
	[InlineData("blue\" onload=\"alert(1)")]
	[InlineData("</script><script>alert(1)</script>")]
	[InlineData("BLUE")]
	[InlineData("blue ")]
	[InlineData("")]
	public void NoText_OtherThanAnEntryOfAList_ComesOut(string hostile)
	{
		ShellAppearanceOptions options = new();

		ShellAppearance result = new ShellAppearance(ShellColorMode.System, hostile, hostile, hostile, -1m).Sanitize(options);

		Assert.Equal(options.Default, result);
		Assert.Contains(result.Scheme, options.Schemes);
		Assert.Contains(result.Style, options.Styles);
		Assert.Contains(result.BaseColor, options.BaseColors);
		Assert.Contains(result.Radius, options.Radii);
	}

	[Fact]
	public void AnAllowedValue_IsTheTextOfTheList_NotTheOneThatWasSent()
	{
		ShellAppearanceOptions options = new();
		string sent = new(['b', 'l', 'u', 'e']);

		ShellAppearance result = (options.Default with { Scheme = sent }).Sanitize(options);

		Assert.Same(options.Schemes.Single(static scheme => scheme == "blue"), result.Scheme);
	}

	// The script of the document writes this form too, so its names and values are fixed.
	[Fact]
	public void TheStoredForm_IsJsonWithTheNamesOfTheScript()
	{
		const string json = """{"mode":"dark","scheme":"blue","style":"new-york","baseColor":"stone","radius":0.3}""";
		ShellAppearance appearance = new(ShellColorMode.Dark, "blue", "new-york", "stone", 0.3m);

		Assert.Equal(json, ShellAppearanceKey.Write(appearance));
		Assert.Equal(appearance, ShellAppearanceKey.Read(json));
		Assert.Equal("ui.pref.shell.appearance", ShellAppearanceKey.Value.CookieName);
		Assert.True(ShellAppearanceKey.Value.ServerVisible);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("dark.dark")]
	[InlineData("{")]
	[InlineData("{}")]
	[InlineData("""{"mode":"purple","scheme":"blue","style":"default","baseColor":"slate","radius":0.5}""")]
	[InlineData("""{"mode":"dark","scheme":"blue","style":"default","baseColor":"slate","radius":1e400}""")]
	[InlineData("""{"mode":"dark","scheme":"blue","style":"default","baseColor":"slate","radius":"0.5rem;}"}""")]
	public void AStoredFormThatCannotBeRead_CountsAsNone(string? json)
		=> Assert.Null(ShellAppearanceKey.Read(json));

	[Theory]
	[InlineData("Modes")]
	[InlineData("Schemes")]
	[InlineData("Styles")]
	[InlineData("BaseColors")]
	[InlineData("Radii")]
	public void AnEmptyList_IsRefusedWhenTheOptionsAreFirstUsed(string list)
	{
		InvalidOperationException error = Refused(options =>
		{
			switch (list)
			{
				case "Modes": options.Modes = []; break;
				case "Schemes": options.Schemes = []; break;
				case "Styles": options.Styles = []; break;
				case "BaseColors": options.BaseColors = []; break;
				default: options.Radii = []; break;
			}
		});

		Assert.Contains($"offer nothing in {list}", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ADefaultOutsideItsList_IsRefusedWhenTheOptionsAreFirstUsed()
	{
		InvalidOperationException error = Refused(static options => options.Schemes = ["blue"]);

		Assert.Contains("'goldbull'", error.Message, StringComparison.Ordinal);
		Assert.Contains("Schemes", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ANameThatIsBlankOrARadiusBelowZero_IsRefused()
	{
		Assert.Contains("without a name", Refused(static options => options.Schemes = ["goldbull", " "]).Message, StringComparison.Ordinal);
		Assert.Contains("below zero", Refused(static options => options.Radii = [0.5m, -1m]).Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheAppearance_SurvivesTheJsonContextRoundTripOfTheStore()
	{
		ShellAppearance appearance = new UiShellOptions().Appearance.Default;

		string json = JsonSerializer.Serialize(appearance, ShellAppearanceKey.Value.TypeInfo);

		Assert.Equal(appearance, JsonSerializer.Deserialize(json, ShellAppearanceKey.Value.TypeInfo));
	}

	private static InvalidOperationException Refused(Action<ShellAppearanceOptions> configure)
	{
		ServiceCollection services = new();
		services.AddUiShell(options => configure(options.Appearance));

		using ServiceProvider provider = services.BuildServiceProvider();

		return Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<UiShellOptions>>().Value);
	}
}
