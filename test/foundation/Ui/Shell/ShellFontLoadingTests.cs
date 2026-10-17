// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers what a document links and runs for its fonts, with the font service on and off. What the script then does only a
/// browser shows.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ShellFontLoadingTests : ShellTestContext
{
	private const string LOCAL_STYLE_SHEET = "_content/GoldBull.Ui.Shell/fonts.css";

	[Fact]
	public void WithTheFontServiceOn_AScriptAsksIt_WithTheLocalStyleSheetToFallBackOn()
	{
		TurnTheFontServiceOn();

		IRenderedComponent<ShellFonts> fonts = Render<ShellFonts>();

		// Inside an element that enhanced navigation keeps, because the script puts the style sheet beside itself.
		IElement script = fonts.Find("div[data-permanent] > script");
		Assert.Equal("_content/GoldBull.Ui.Shell/fonts.js", script.GetAttribute("src"));
		Assert.True(script.HasAttribute("async"));
		Assert.StartsWith("https://fonts.googleapis.com/css2?", script.GetAttribute("data-cdn"), StringComparison.Ordinal);
		Assert.Equal(LOCAL_STYLE_SHEET, script.GetAttribute("data-fallback"));
		// No style sheet of the markup holds up the first paint or competes with the one the script chooses.
		Assert.Empty(fonts.FindAll("div[data-permanent] > link"));
	}

	[Fact]
	public void WithTheFontServiceOn_TheLocalStyleSheetAppliesWithoutScripts()
	{
		TurnTheFontServiceOn();

		IRenderedComponent<ShellFonts> fonts = Render<ShellFonts>();

		Assert.Contains($"href=\"{LOCAL_STYLE_SHEET}\"", fonts.Find("div[data-permanent] > noscript").InnerHtml, StringComparison.Ordinal);
	}

	[Fact]
	public void NothingIsInline_SoAStrictContentSecurityPolicyAllowsIt()
	{
		TurnTheFontServiceOn();

		IRenderedComponent<ShellFonts> fonts = Render<ShellFonts>();

		Assert.All(fonts.FindAll("script"), static script => Assert.Empty(script.TextContent.Trim()));
		Assert.Empty(fonts.FindAll("style"));
		Assert.DoesNotContain(
			fonts.FindAll("*").SelectMany(static element => element.Attributes),
			static attribute => attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || string.Equals(attribute.Name, "style", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void TheFontService_IsAskedForTheFacesOfTheLocalStyleSheet()
	{
		TurnTheFontServiceOn();

		IElement script = Render<ShellFonts>().Find("script");
		// A range of weights is "100 900" in a style sheet and "100..900" in the address of the service.
		IGrouping<string, string>[] local = [.. FontFace()
			.Matches(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "shell-wwwroot", "fonts.css")))
			.GroupBy(
				static face => face.Groups["family"].Value,
				static face => face.Groups["weight"].Value.Replace(" ", "..", StringComparison.Ordinal))];

		string[] expected = [.. local.Select(static family => $"{family.Key}:wght@{string.Join(';', family)}")];
		string[] asked = [.. script.GetAttribute("data-cdn")!.Split('?', '&')
			.Where(static part => part.StartsWith("family=", StringComparison.Ordinal))
			.Select(static part => part["family=".Length..].Replace('+', ' '))];

		Assert.Equal(expected.Order(StringComparer.Ordinal), asked.Order(StringComparer.Ordinal));
		// The families the script waits for.
		Assert.Equal(
			local.Select(static family => family.Key).Order(StringComparer.Ordinal),
			script.GetAttribute("data-families")!.Split(',').Order(StringComparer.Ordinal));
	}

	[Fact]
	public void WithTheFontServiceOff_TheLocalStyleSheetIsLinkedAndNothingRuns()
	{
		Services.Configure<UiShellOptions>(static options => options.UseFontCdn = false);

		IRenderedComponent<ShellFonts> fonts = Render<ShellFonts>();

		IElement link = Assert.Single(fonts.FindAll("link"));
		Assert.Equal("stylesheet", link.GetAttribute("rel"));
		Assert.Equal(LOCAL_STYLE_SHEET, link.GetAttribute("href"));
		Assert.Empty(fonts.FindAll("script"));
		Assert.Empty(fonts.FindAll("noscript"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheDocument_NamesGoogleOnlyWithTheFontServiceOn(bool useFontCdn)
	{
		Services.Configure<UiShellOptions>(options => options.UseFontCdn = useFontCdn);
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		// The document renders this page without a render mode, which a test can render.
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		IRenderedComponent<ShellDocument> document = Render<ShellDocument>();

		Assert.Contains(LOCAL_STYLE_SHEET, document.Markup, StringComparison.Ordinal);
		Assert.Equal(useFontCdn, document.Markup.Contains("fonts.googleapis.com", StringComparison.Ordinal));
		Assert.Equal(useFontCdn, document.Markup.Contains("google", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void ByDefault_TheDocumentNamesNoAddressOfGoogle_AndLinksTheStyleSheetOfThePackage()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		IRenderedComponent<ShellDocument> document = Render<ShellDocument>();

		Assert.Single(document.FindAll($"link[rel='stylesheet'][href='{LOCAL_STYLE_SHEET}']"));
		Assert.DoesNotContain("google", document.Markup, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("gstatic", document.Markup, StringComparison.OrdinalIgnoreCase);
	}

	private void TurnTheFontServiceOn() => Services.Configure<UiShellOptions>(static options => options.UseFontCdn = true);

	[GeneratedRegex(@"@font-face\s*\{[^}]*?font-family:\s*""(?<family>[^""]+)"";[^}]*?font-weight:\s*(?<weight>[0-9 ]+);", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FontFace();
}
