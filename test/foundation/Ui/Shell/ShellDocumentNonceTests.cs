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
/// Covers the nonce that the document puts on the inline scripts it runs, so that a strict content security policy lets
/// them run and nothing else inline.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellDocumentNonceTests : ShellTestContext
{
	private const string NONCE = "dGVzdC1ub25jZS0wMDAwMQ==";

	[Fact]
	public void BothExecutedInlineScripts_CarryTheNonceOfTheRequest()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(new FakeNonce(NONCE));

		IElement[] inline = [.. document.FindAll("script").Where(static script => !script.HasAttribute("src") && script.Id != "lumeo-theme-defaults")];
		Assert.Equal(2, inline.Length);
		Assert.Contains(inline, static script => script.TextContent.Contains("window.lumeoCdn", StringComparison.Ordinal));
		Assert.Contains(inline, static script => script.TextContent.Contains("localStorage", StringComparison.Ordinal));
		Assert.All(inline, static script => Assert.Equal(NONCE, script.GetAttribute("nonce")));
	}

	[Fact]
	public void TheScriptThatSetsTheKitAddresses_HandsItsNonceToTheCodeEditor()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(new FakeNonce(NONCE));

		IElement script = document.FindAll("script").Single(static script => script.TextContent.Contains("window.lumeoCdn", StringComparison.Ordinal));
		// The vendored @codemirror/view reads window.lumeoCdn.cspNonce, and a browser keeps the nonce only in the property.
		Assert.Contains("cspNonce: document.currentScript?.nonce ?? \"\"", script.TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void TheJsonDataBlock_NeedsNoNonce()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(new FakeNonce(NONCE));

		Assert.False(document.Find("script#lumeo-theme-defaults").HasAttribute("nonce"));
		Assert.All(document.FindAll("script[src]"), static script => Assert.False(script.HasAttribute("nonce")));
	}

	[Fact]
	public void WithoutAService_NoNonceAttributeIsRendered()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(null);

		Assert.Empty(document.FindAll("[nonce]"));
	}

	[Fact]
	public void WithANullNonce_NoNonceAttributeIsRendered()
	{
		IRenderedComponent<ShellDocument> document = RenderDocument(new FakeNonce(null));

		Assert.Empty(document.FindAll("[nonce]"));
	}

	// The document renders this page without a render mode, which a test can render.
	private IRenderedComponent<ShellDocument> RenderDocument(IUiRequestNonce? nonce)
	{
		if (nonce is not null)
		{
			Services.AddSingleton(nonce);
		}

		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		return Render<ShellDocument>();
	}

	private sealed class FakeNonce(string? nonce) : IUiRequestNonce
	{
		public string? Nonce => nonce;
	}
}
