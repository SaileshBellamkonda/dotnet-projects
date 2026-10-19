// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Renders the trail of workflows above an instance: the order and the addresses of its crumbs, how a long or a cut trail
/// shows, how equal names are told apart, and the markup a screen reader reads.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowBreadcrumbTests : WorkflowUiTestContext
{
	[Fact]
	public void TheCrumbs_AreTheListOfWorkflows_TheAncestorsInOrder_AndTheCurrentPage()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([Entry("a-1", "Order"), Entry("b-2", "Shipment"), Entry("c-3")], "Pack");

		Assert.Equal(["Workflows", "Order", "Shipment", "c-3", "Pack"], Crumbs(cut));
		Assert.Equal(["a-1", "b-2", "c-3"], cut.FindAll("li a").Skip(1).Select(static link => link.GetAttribute("title")));
		Assert.Empty(cut.FindAll("[data-testid=wf-breadcrumb-expand]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-breadcrumb-cut]"));
	}

	[Fact]
	public void AWorkflowThatWasNotReachedFromAnother_HasTheListAndItself()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([], "Pack");

		Assert.Equal(["Workflows", "Pack"], Crumbs(cut));
		Assert.Equal("workflow/hubs/default/instances", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	public void ACrumb_LeadsToItsInstanceInTheHub_AndToTheExecutionItsAddressNamed()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(
			[Entry("order/2024 #1?", "Order", "e 1&x=2"), Entry("ship-7", "Shipment")],
			"Pack",
			hub: "team a");

		Assert.Equal(
			[
				"workflow/hubs/team%20a/instances/order/2024%20%231%3F?execution=e%201%26x%3D2",
				"workflow/hubs/team%20a/instances/ship-7",
			],
			cut.FindAll("li a").Skip(1).Select(static link => link.GetAttribute("href")));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("e-1")]
	public void AnInstanceWithoutAPageOfItsOwn_LeadsToTheListFilteredByItsId(string? executionId)
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([Entry("a/../b", "Order", executionId)], "Pack");

		string address = cut.FindAll("li a")[1].GetAttribute("href")!;

		// The list takes no execution, and a second question mark would make the execution a part of the id it filters by.
		Assert.Equal("workflow/hubs/default/instances?id=a%2F..%2Fb", address);
		Assert.Equal("a/../b", WorkflowAddress.QueryValue("https://app.example/" + address, InstanceFilters.ID_PARAMETER));
	}

	[Fact]
	public void TheFirstCrumb_LeadsBackToTheListAsItWasFiltered()
	{
		InstanceListReturn back = Services.GetRequiredService<InstanceListReturn>();
		back.Remember("default", InstanceFilters.From("https://app.example/instances?name=Order"));

		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(
			[Entry("a-1", "Order")],
			"Pack",
			listAddress: back.Address(Links("default").Instances, "default"));

		IElement first = cut.FindAll("li a")[0];
		Assert.Equal("Workflows", first.TextContent.Trim());
		Assert.Equal("wf-detail-back", first.GetAttribute("data-testid"));
		Assert.Equal("workflow/hubs/default/instances?name=Order", first.GetAttribute("href"));
	}

	[Fact]
	public void TheTrail_IsOneNamedNavigationOfAList_WithTheCurrentPageMarkedOnTheLastItemAlone()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(6), "Pack", truncated: true);

		IElement navigation = Assert.Single(cut.FindAll("nav"));
		Assert.Equal("Workflow trail", navigation.GetAttribute("aria-label"));
		IElement list = Assert.Single(navigation.Children);
		Assert.Equal("OL", list.TagName);
		Assert.All(list.Children, static item => Assert.Equal("LI", item.TagName));
		IElement current = Assert.Single(cut.FindAll("[aria-current]"));
		Assert.Equal("page", current.GetAttribute("aria-current"));
		Assert.Same(list.Children[^1], current.ParentElement);
		// The separators are the only items a screen reader does not hear.
		Assert.All(list.Children.Where(static (_, index) => index % 2 == 1), static item => Assert.Equal("true", item.GetAttribute("aria-hidden")));
		Assert.All(list.Children.Where(static (_, index) => index % 2 == 0), static item => Assert.Null(item.GetAttribute("aria-hidden")));
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(3, false)]
	[InlineData(4, false)]
	[InlineData(6, true)]
	public async Task EveryLink_HasAnAddress(int ancestors, bool expand)
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(ancestors), "Pack");

		if (expand)
		{
			await ExpandAsync(cut).ConfigureAwait(true);
		}

		Assert.All(cut.FindAll("a"), static link => Assert.StartsWith("workflow/hubs/default/instances", link.GetAttribute("href"), StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(4, "Show 1 more level")]
	[InlineData(6, "Show 3 more levels")]
	public async Task ALongTrail_ShowsTheFirstAndTheLastTwo_UntilItIsExpanded(int ancestors, string button)
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(ancestors), "Pack");

		Assert.Equal(["Workflows", "w0", button, $"w{ancestors - 2}", $"w{ancestors - 1}", "Pack"], Crumbs(cut));
		IElement expand = cut.Find("[data-testid=wf-breadcrumb-expand]");
		Assert.Equal("button", expand.GetAttribute("type"));

		await ExpandAsync(cut).ConfigureAwait(true);

		Assert.Equal(["Workflows", .. Enumerable.Range(0, ancestors).Select(static index => $"w{index}"), "Pack"], Crumbs(cut));
		Assert.Empty(cut.FindAll("[data-testid=wf-breadcrumb-expand]"));
	}

	[Fact]
	public async Task Expanding_PutsTheFocusOnTheFirstCrumbItRevealed()
	{
		// The script of the component library, which moves the focus to an element by its id.
		BunitJSModuleInterop script = JSInterop.SetupModule(static invocation => invocation.Arguments is [string path, ..]
			&& path.StartsWith("./_content/Lumeo/js/components.js", StringComparison.Ordinal));
		script.Mode = JSRuntimeMode.Loose;
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(6), "Pack");

		await ExpandAsync(cut).ConfigureAwait(true);

		string id = (string)script.Invocations["focusElementById"].Single().Arguments[0]!;
		Assert.Equal("w1", cut.Find($"[id='{id}']").TextContent.Trim());
	}

	[Fact]
	public async Task AnExpandedTrail_StaysSoWhenNamesArrive_AndCollapsesWhenTheUserMovesOn()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(5), "Pack");
		await ExpandAsync(cut).ConfigureAwait(true);

		cut.Render(parameters => parameters
			.Add(static component => component.Ancestors, [.. Walk(5).Select(static entry => entry with { Name = $"N {entry.InstanceId}" })])
			.Add(static component => component.CurrentLabel, "Packing"));
		Assert.Empty(cut.FindAll("[data-testid=wf-breadcrumb-expand]"));

		// A child of the page: the same component, now with one crumb more.
		cut.Render(parameters => parameters.Add(static component => component.Ancestors, Walk(6)));
		Assert.NotEmpty(cut.FindAll("[data-testid=wf-breadcrumb-expand]"));

		// And back: what was expanded before the move is not opened again by itself.
		cut.Render(parameters => parameters.Add(static component => component.Ancestors, Walk(5)));
		Assert.NotEmpty(cut.FindAll("[data-testid=wf-breadcrumb-expand]"));
	}

	[Theory]
	[InlineData(2)]
	[InlineData(6)]
	public void ACutTrail_SaysSoAfterTheFirstCrumb(int ancestors)
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(Walk(ancestors), "Pack", truncated: true);

		// The item after the first ancestor, past its separator.
		IElement marker = cut.Find("[data-testid=wf-breadcrumb-cut]");
		Assert.Equal("LI", marker.TagName);
		Assert.Equal("wf-breadcrumb-cut", cut.FindAll("ol > li")[4].GetAttribute("data-testid"));
		// A screen reader hears the sentence once: the dots are for the eye only.
		Assert.Equal("true", marker.Children[0].GetAttribute("aria-hidden"));
		Assert.Equal("…", marker.Children[0].TextContent);
		Assert.Equal("More levels not shown", marker.Children[0].GetAttribute("title"));
		Assert.Equal("ui-visually-hidden", marker.Children[1].ClassName);
		Assert.Equal("More levels not shown", marker.Children[1].TextContent);
		Assert.Equal(2, marker.Children.Length);
	}

	[Fact]
	public void EqualNames_AreToldApartByTheId()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail(
			[Entry("o-1", "Order"), Entry("s-1", "Shipment"), Entry("o-2", "Order")],
			"Pack");

		Assert.Equal(["Workflows", "Order (o-1)", "Shipment", "Order (o-2)", "Pack"], Crumbs(cut));
		Assert.Equal([" (o-1)", " (o-2)"], cut.FindAll("a .ui-visually-hidden").Select(static hidden => hidden.TextContent));
	}

	[Fact]
	public void AnAncestorWithTheNameOfTheCurrentPage_IsToldApartByItsId()
	{
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([Entry("p-1", "Pack"), Entry("s-1", "Shipment")], "Pack");

		Assert.Equal(["Workflows", "Pack (p-1)", "Shipment", "Pack"], Crumbs(cut));
	}

	[Fact]
	public void CrumbsWithoutANameReadByTheirId_WithNothingAdded()
	{
		// An empty name is no name; an id that is the current label already says which one it is.
		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([Entry("a-1"), Entry("b-2", string.Empty), Entry("c-3")], "c-3");

		Assert.Equal(["Workflows", "a-1", "b-2", "c-3", "c-3"], Crumbs(cut));
		Assert.Empty(cut.FindAll(".ui-visually-hidden"));
	}

	[Fact]
	public void ALongLabel_IsHeldInAnElementThatCanCutIt()
	{
		string name = new('x', 200);

		IRenderedComponent<WorkflowBreadcrumb> cut = RenderTrail([Entry("a-1", name)], name);

		Assert.Equal([name, name], cut.FindAll(".wf-breadcrumb .wf-breadcrumb-label").Select(static label => label.TextContent));
	}

	private static TrailEntry Entry(string instanceId, string? name = null, string? executionId = null) => new(instanceId, name, executionId);

	private static TrailEntry[] Walk(int ancestors) => [.. Enumerable.Range(0, ancestors).Select(static index => Entry($"w{index}"))];

	// What each item that is not a separator reads.
	private static string[] Crumbs(IRenderedComponent<WorkflowBreadcrumb> cut)
		=> [.. cut.FindAll("ol > li:not([aria-hidden=true])").Select(static item => item.TextContent.Trim())];

	private static Task ExpandAsync(IRenderedComponent<WorkflowBreadcrumb> cut)
		=> cut.Find("[data-testid=wf-breadcrumb-expand]").ClickAsync();

	private WorkflowHubUrls Links(string hub) => Services.GetRequiredService<WorkflowUiUrls>().ForHub(hub);

	private IRenderedComponent<WorkflowBreadcrumb> RenderTrail(
		IReadOnlyList<TrailEntry> ancestors,
		string currentLabel,
		bool truncated = false,
		string hub = "default",
		string? listAddress = null)
		=> Render<WorkflowBreadcrumb>(parameters => parameters
			.Add(static component => component.ListAddress, listAddress ?? Links(hub).Instances)
			.Add(static component => component.Ancestors, ancestors)
			.Add(static component => component.CurrentLabel, currentLabel)
			.Add(static component => component.Truncated, truncated)
			.Add(static component => component.HubLinks, Links(hub)));
}
