// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers what the document links and runs, and how a link of it is followed before the page becomes interactive. A
/// circuit is told the address of the page it starts on, so a link followed in that time must load the next page anew:
/// patched in by an enhanced navigation, the next page would sit under the address of the page the circuit renders.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellDocumentNavigationTests : ShellTestContext
{
	private const string OPT_OUT = "<body data-enhance-nav=\"false\">";

	private static readonly string[] _schemes = ["zinc", "blue", "green", "rose", "orange", "violet", "amber", "teal"];

	[Fact]
	public void ByDefault_ALinkOfThePageRenderedAhead_LoadsThePageAnew()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		Assert.Contains(OPT_OUT, document.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WithServerRendering_ALinkOfThePageRenderedAhead_LoadsThePageAnew()
	{
		Services.Configure<UiShellOptions>(static options => options.RenderMode = RenderMode.InteractiveServer);

		IRenderedComponent<ShellDocument> document = RenderDocument();

		Assert.Contains(OPT_OUT, document.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WithAutomaticRendering_ALinkOfThePageRenderedAhead_LoadsThePageAnew()
	{
		Services.Configure<UiShellOptions>(static options => options.RenderMode = RenderMode.InteractiveAuto);

		IRenderedComponent<ShellDocument> document = RenderDocument();

		Assert.Contains(OPT_OUT, document.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WithWebAssembly_NavigationStaysEnhanced_AsTheBrowserReadsTheAddressWhenItStarts()
	{
		Services.Configure<UiShellOptions>(static options => options.RenderMode = RenderMode.InteractiveWebAssembly);

		IRenderedComponent<ShellDocument> document = RenderDocument();

		Assert.DoesNotContain("data-enhance-nav", document.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheDocument_LinksTheStyleSheetsOfLumeoThenOfTheKitAndTheShell()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		string?[] styleSheets = [.. document.FindAll("link[rel='stylesheet']").Select(static link => link.GetAttribute("href"))];

		Assert.Equal(
			[
				"_content/Lumeo/css/lumeo.css",
				"_content/Lumeo/css/lumeo-utilities.css",
				.. _schemes.Select(static scheme => $"_content/Lumeo/css/themes/_{scheme}.css"),
				"_content/GoldBull.Ui.Shell/goldbull-scheme.css",
				"_content/GoldBull.Ui/ui.css",
				"_content/GoldBull.Ui.Shell/shell.css",
			],
			styleSheets.Where(static href => !href!.EndsWith("fonts.css", StringComparison.Ordinal)));
	}

	[Fact]
	public void TheCodeEditorAndTheCharts_AreToldTheCopiesOfTheKit_BeforeTheThemeScriptOfLumeo()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		IElement[] scripts = [.. document.FindAll("script")];
		int configured = Array.FindIndex(scripts, static script => script.TextContent.Contains("window.lumeoCdn", StringComparison.Ordinal));
		int theme = Array.FindIndex(scripts, static script => script.GetAttribute("src") == "_content/Lumeo/js/theme.js");

		Assert.True(configured >= 0 && configured < theme, "The addresses are set before the theme script of Lumeo runs.");
		Assert.Contains("_content/GoldBull.Ui/vendor/codemirror", scripts[configured].TextContent, StringComparison.Ordinal);
		Assert.Contains("_content/GoldBull.Ui/vendor/echarts/echarts.min.js", scripts[configured].TextContent, StringComparison.Ordinal);
		// Lumeo imports its component script itself when a component needs it.
		Assert.DoesNotContain(scripts, static script => script.GetAttribute("src")?.EndsWith("components.js", StringComparison.Ordinal) == true);
	}

	[Fact]
	public void ByDefault_NothingOfTheDocument_ComesFromAnotherHost()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		string[] addresses = [.. document.FindAll("[href], [src]").Select(static element => element.GetAttribute("href") ?? element.GetAttribute("src")!)];

		Assert.NotEmpty(addresses);
		// The base is the path of the application; everything else is relative to it, or empty data.
		Assert.All(addresses, static address => Assert.False(
			address.StartsWith("//", StringComparison.Ordinal) || address.Contains("://", StringComparison.Ordinal),
			$"{address} names another host."));
		Assert.All(document.FindAll("script"), static script => Assert.DoesNotContain("://", script.TextContent, StringComparison.Ordinal));
	}

	// The document renders this page without a render mode, which a test can render.
	private IRenderedComponent<ShellDocument> RenderDocument()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		return Render<ShellDocument>();
	}
}
