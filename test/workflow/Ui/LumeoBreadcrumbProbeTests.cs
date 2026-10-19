// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Pins what the screens rely on in Lumeo: a link passes a click handler to its anchor, and the markup of the breadcrumb
/// parts. A new version of the library that changes one of them fails here.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LumeoBreadcrumbProbeTests : WorkflowUiTestContext
{
	[Fact]
	public async Task ALink_PassesItsClickHandlerToTheAnchor_AndLeavesTheAddressAndTheDefaultAlone()
	{
		MouseEventArgs? received = null;
		IRenderedComponent<Lumeo.Link> link = Render<Lumeo.Link>(parameters => parameters
			.Add(static component => component.Href, "hubs/default/instances/order-42")
			.AddUnmatched("onclick", EventCallback.Factory.Create<MouseEventArgs>(this, args => received = args)));

		IElement anchor = link.Find("a");
		await anchor.ClickAsync(new MouseEventArgs { Button = 0, CtrlKey = true, MetaKey = true, ShiftKey = true, AltKey = true }).ConfigureAwait(true);

		// What the rule that tells a plain click from a modified one reads.
		Assert.NotNull(received);
		Assert.Equal(0, received.Button);
		Assert.True(received.CtrlKey && received.MetaKey && received.ShiftKey && received.AltKey);
		Assert.Equal("hubs/default/instances/order-42", link.Find("a").GetAttribute("href"));
		// Nothing asks the browser to cancel the click or to stop it: the anchor navigates as an anchor does.
		Assert.DoesNotContain(":preventDefault", link.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(":stopPropagation", link.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ABreadcrumbLink_PassesItsClickHandlerToTheAnchor()
	{
		int clicks = 0;
		IRenderedComponent<Lumeo.BreadcrumbLink> link = Render<Lumeo.BreadcrumbLink>(parameters => parameters
			.Add(static component => component.Href, "a")
			.AddUnmatched("onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => clicks++)));

		await link.Find("a").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Assert.Equal(1, clicks);
		Assert.Equal("a", link.Find("a").GetAttribute("href"));
	}

	[Fact]
	public void ABreadcrumbLink_WithoutAnAddress_PointsAtAHash()
		=> Assert.Equal("#", Render<Lumeo.BreadcrumbLink>().Find("a").GetAttribute("href"));

	[Fact]
	public void ABreadcrumb_IsANavigationOfAnOrderedList_NamedBreadcrumbUnlessAnAttributeNamesIt()
	{
		IElement unnamed = Render<Lumeo.Breadcrumb>(static parameters => parameters.AddChildContent<Lumeo.BreadcrumbList>()).Find("nav");
		IElement named = Render<Lumeo.Breadcrumb>(static parameters => parameters
			.AddUnmatched("aria-label", "Workflow trail")
			.AddChildContent<Lumeo.BreadcrumbList>()).Find("nav");

		Assert.Equal("breadcrumb", unnamed.GetAttribute("aria-label"));
		// The attribute replaces the name of the library: no wrapping navigation is needed.
		Assert.Equal("Workflow trail", named.GetAttribute("aria-label"));
		Assert.Equal("OL", Assert.Single(named.Children).TagName);
	}

	[Fact]
	public void TheParts_RenderTheirItems_WithTheSeparatorAndTheEllipsisHiddenFromTheReader_AndTheCurrentPageMarked()
	{
		IRenderedComponent<Lumeo.BreadcrumbList> list = Render<Lumeo.BreadcrumbList>(static parameters => parameters
			.AddChildContent<Lumeo.BreadcrumbItem>(static item => item.AddChildContent("first"))
			.AddChildContent<Lumeo.BreadcrumbSeparator>()
			.AddChildContent<Lumeo.BreadcrumbEllipsis>()
			.AddChildContent<Lumeo.BreadcrumbItem>(static item => item.AddChildContent<Lumeo.BreadcrumbPage>(static page => page.AddChildContent("current"))));

		IElement[] items = [.. list.Find("ol").Children];

		// Every part is its own list item, the ellipsis included, so none of them goes inside a BreadcrumbItem.
		Assert.All(items, static item => Assert.Equal("LI", item.TagName));
		Assert.Equal(4, items.Length);
		Assert.Equal("presentation", items[1].GetAttribute("role"));
		Assert.Equal("true", items[1].GetAttribute("aria-hidden"));
		Assert.Equal("presentation", items[2].GetAttribute("role"));
		Assert.Null(items[2].GetAttribute("aria-hidden"));
		Assert.Equal("More", items[2].QuerySelector(".sr-only")?.TextContent);
		IElement current = Assert.Single(items[3].Children);
		Assert.Equal("SPAN", current.TagName);
		Assert.Equal("page", current.GetAttribute("aria-current"));
		Assert.Equal("link", current.GetAttribute("role"));
		Assert.Equal("true", current.GetAttribute("aria-disabled"));
	}
}
