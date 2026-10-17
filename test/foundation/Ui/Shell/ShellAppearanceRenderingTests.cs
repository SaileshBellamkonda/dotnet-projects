// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the appearance in the page the server sends: the attributes of the html element and the tag that the theme
/// script of Lumeo reads, from what came with the request, checked.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ShellAppearanceRenderingTests : ShellTestContext
{
	private const string COOKIE = "ui.pref.shell.appearance";
	private const string DEFAULT_HTML = """<html lang="en" data-theme="goldbull" style="--radius: 0.5rem">""";
	private const string DEFAULT_TAG = """{"mode":"system","theme":"goldbull","radius":"0.5","style":"default","baseColor":"slate"}""";

	[Fact]
	public void WithoutACookie_ThePageHasTheDefaultAppearance()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		Assert.Contains(DEFAULT_HTML, document.Markup, StringComparison.Ordinal);
		Assert.Equal(DEFAULT_TAG, Tag(document));
	}

	[Fact]
	public void TheStoredAppearance_IsInTheElementAndInTheTag()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(
			(COOKIE, """{"mode":"dark","scheme":"blue","style":"new-york","baseColor":"stone","radius":0.3}"""));

		Assert.Contains(
			"""<html lang="en" class="dark style-new-york" data-theme="blue" data-base-color="stone" style="--radius: 0.3rem">""",
			document.Markup,
			StringComparison.Ordinal);
		Assert.Equal("""{"mode":"dark","theme":"blue","radius":"0.3","style":"new-york","baseColor":"stone","dark":true}""", Tag(document));
	}

	[Fact]
	public void LightMode_HasNoDarkClassAndSaysSoInTheTag()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(
			(COOKIE, """{"mode":"light","scheme":"zinc","style":"default","baseColor":"slate","radius":0}"""));

		// Zinc is the scheme of Lumeo's own style sheet, which has no attribute.
		Assert.Contains("""<html lang="en" style="--radius: 0rem">""", document.Markup, StringComparison.Ordinal);
		Assert.Contains("\"dark\":false", Tag(document), StringComparison.Ordinal);
	}

	[Fact]
	public void TheModeOfTheSystem_LeavesDarkToTheBrowser()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(
			(COOKIE, """{"mode":"system","scheme":"goldbull","style":"default","baseColor":"slate","radius":0.5}"""));

		Assert.Contains(DEFAULT_HTML, document.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("\"dark\"", Tag(document), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("\"><script>alert(1)</script>")]
	[InlineData("%22%3E%3Cscript%3Ealert(1)%3C%2Fscript%3E")]
	[InlineData("""{"mode":"system","scheme":"\"><script>alert(1)</script>","style":"x","baseColor":"x","radius":0.5}""")]
	[InlineData("""{"mode":"system","scheme":"</script><script>alert(1)","style":"default","baseColor":"slate","radius":0.5}""")]
	[InlineData("""{"mode":"system","scheme":"evil-scheme","style":"evil-style","baseColor":"evil-base","radius":9999}""")]
	[InlineData("""{"mode":"system","scheme":"goldbull","style":"default","baseColor":"slate","radius":"1rem;background:url(//evil)"}""")]
	[InlineData("not json at all")]
	[InlineData("{")]
	public void AHostileCookie_RendersTheDefaultAndNothingOfItself(string hostile)
	{
		IRenderedComponent<ShellDocument> document = RenderDocument((COOKIE, hostile));

		Assert.Equal(DEFAULT_TAG, Tag(document));
		Assert.Contains(DEFAULT_HTML, document.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("alert(1)", document.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("evil", document.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("9999", Tag(document), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("dark.dark", "dark")]
	[InlineData("light.light", "light")]
	[InlineData("system.dark", "system")]
	public void TheCookieOfAnEarlierVersion_StillGivesTheMode(string old, string mode)
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(("ui-theme", old));

		Assert.Contains($"\"mode\":\"{mode}\"", Tag(document), StringComparison.Ordinal);
		Assert.Equal(mode == "dark", document.Markup.Contains("<html lang=\"en\" class=\"dark\"", StringComparison.Ordinal));
	}

	[Fact]
	public void TheCookieOfAnEarlierVersion_CountsForNothingOnceThereIsAnAppearance()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(("ui-theme", "dark.dark"), (COOKIE, "{"));

		Assert.Equal(DEFAULT_TAG, Tag(document));
	}

	[Fact]
	public void AValueTheHostDoesNotOffer_IsReplacedByItsDefault_AndOnlyOfferedSchemesAreLinked()
	{
		Services.Configure<UiShellOptions>(static options => options.Appearance.Schemes = ["goldbull", "blue"]);

		IRenderedComponent<ShellDocument> document = RenderDocument(
			(COOKIE, """{"mode":"dark","scheme":"rose","style":"default","baseColor":"slate","radius":0.5}"""));

		Assert.Contains("class=\"dark\" data-theme=\"goldbull\"", document.Markup, StringComparison.Ordinal);
		Assert.Equal(
			["_content/Lumeo/css/themes/_blue.css"],
			document.FindAll("link[rel='stylesheet']").Select(static link => link.GetAttribute("href")).Where(static href => href!.Contains("/themes/", StringComparison.Ordinal)));
	}

	[Fact]
	public void TheScripts_RunInTheOrderThatSeedsTheStorageBeforeTheThemeScriptReadsIt()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		IElement[] scripts = [.. document.FindAll("script")];
		int tag = Array.FindIndex(scripts, static script => script.Id == "lumeo-theme-defaults");
		int seed = Array.FindIndex(scripts, static script => script.TextContent.Contains("theme-mode", StringComparison.Ordinal));
		int theme = Array.FindIndex(scripts, static script => script.GetAttribute("src") == "_content/Lumeo/js/theme.js");
		int writeBack = Array.FindIndex(scripts, static script => script.GetAttribute("src") == "_content/GoldBull.Ui.Shell/shell.appearance.js");

		Assert.True(tag >= 0 && tag < seed && seed < theme && theme < writeBack, $"tag {tag}, seed {seed}, theme {theme}, write-back {writeBack}");
		// The script that seeds is the same for everyone, so a policy can name its hash.
		Assert.DoesNotContain("goldbull", scripts[seed].TextContent, StringComparison.Ordinal);
	}

	private static string Tag(IRenderedComponent<ShellDocument> document) => DefaultsTag().Match(document.Markup).Groups["json"].Value;

	// The document renders this page without a render mode, which a test can render.
	private IRenderedComponent<ShellDocument> RenderDocument(params (string Name, string Value)[] cookies)
	{
		Services.AddSingleton<IUiRequestPreferences>(new FakeRequest(cookies.ToDictionary(static cookie => cookie.Name, static cookie => cookie.Value, StringComparer.Ordinal)));
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		return Render<ShellDocument>();
	}

	[GeneratedRegex("<script id=\"lumeo-theme-defaults\" type=\"application/json\">(?<json>.*?)</script>", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DefaultsTag();

	private sealed class FakeRequest(Dictionary<string, string> cookies) : IUiRequestPreferences
	{
		public string? GetPreference(string name) => cookies.GetValueOrDefault(name);
	}
}
