// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the icon that the document of the shell links, so that a browser never asks the server for <c>/favicon.ico</c>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellFaviconTests : ShellTestContext
{
	private const string PACKAGE_ICON = "_content/GoldBull.Ui.Shell/favicon.svg";

	[Fact]
	public void ByDefault_TheDocumentLinksTheIconOfThePackage()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument();

		IElement icon = Assert.Single(document.FindAll("link[rel='icon']"));
		Assert.Equal(PACKAGE_ICON, icon.GetAttribute("href"));
		Assert.Equal("image/svg+xml", icon.GetAttribute("type"));
	}

	[Fact]
	public void AnAddressOfTheHost_TakesThePlaceOfTheIconOfThePackage()
	{
		Services.Configure<UiShellOptions>(static options => options.FaviconPath = "brand/icon.png");

		IRenderedComponent<ShellDocument> document = RenderDocument();

		// The type is not known for an address of the host's, so the browser finds it out.
		IElement icon = Assert.Single(document.FindAll("link[rel='icon']"));
		Assert.Equal("brand/icon.png", icon.GetAttribute("href"));
		Assert.False(icon.HasAttribute("type"));
		Assert.DoesNotContain("favicon.svg", document.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public void AnEmptyAddress_LinksAnEmptyIcon_SoThatTheBrowserAsksForNone(string address)
	{
		Services.Configure<UiShellOptions>(options => options.FaviconPath = address);

		IRenderedComponent<ShellDocument> document = RenderDocument();

		IElement icon = Assert.Single(document.FindAll("link[rel='icon']"));
		Assert.Equal("data:,", icon.GetAttribute("href"));
		Assert.DoesNotContain("favicon", document.Markup, StringComparison.Ordinal);
	}

	// The pages that the server half writes link what the shell names through IUiDocumentIcon: it must be what the document links.
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("brand/icon.png")]
	public void ThePagesOfTheServerHalf_LinkTheIconOfTheDocument(string? address)
	{
		Services.Configure<UiShellOptions>(options => options.FaviconPath = address);

		IRenderedComponent<ShellDocument> document = RenderDocument();

		IElement icon = Assert.Single(document.FindAll("link[rel='icon']"));
		IUiDocumentIcon named = Services.GetRequiredService<IUiDocumentIcon>();
		Assert.Equal(icon.GetAttribute("href"), named.Href);
		Assert.Equal(icon.GetAttribute("type"), named.MediaType);
	}

	[Fact]
	public void TheIconOfThePackage_IsAFileOfIt()
		=> Assert.True(
			File.Exists(Path.Combine(AppContext.BaseDirectory, "shell-wwwroot", "favicon.svg")),
			"The document links " + PACKAGE_ICON + ", which is not a file of the package.");

	// The document renders this page without a render mode, which a test can render.
	private IRenderedComponent<ShellDocument> RenderDocument()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		return Render<ShellDocument>();
	}
}
