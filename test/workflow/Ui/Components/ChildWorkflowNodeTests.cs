// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Renders the child workflow tree against a <see cref="FakeWorkflowApiClient"/>: reading on expand only and once, nested
/// branches, further pages, a failed read, and no branch to open where the API lists no children.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChildWorkflowNodeTests : WorkflowUiTestContext
{
	[Fact]
	public void ChildrenAreReadOnExpand_AndOnlyOnce()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Assert.Equal(0, Reads);

		Toggle(cut, "root");
		Assert.Equal("true", Item(cut, "root").GetAttribute("aria-expanded"));
		Assert.Contains("workflow/hubs/default/instances/root%3A0", Links(cut));

		Toggle(cut, "root");
		Assert.Equal("false", Item(cut, "root").GetAttribute("aria-expanded"));
		Toggle(cut, "root");

		Assert.Equal(1, Reads);
		Assert.Contains("children:default:root::", ApiClient.Calls);
	}

	[Fact]
	public void AChildExpandsItsOwnChildren()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));
		ApiClient.ChildPages[("root:0", string.Empty)] = Page(null, Child("grandchild"));

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		Toggle(cut, "root:0");

		Assert.Contains("workflow/hubs/default/instances/grandchild", Links(cut));
		Assert.Contains("children:default:root:0:e-root:0:", ApiClient.Calls);
	}

	[Fact]
	public void HiddenChildrenAreListedAtEveryDepth_AndOnlyTheyAreMarked()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("kept-out") with { IsHidden = true }, Child("shown"));
		ApiClient.ChildPages[("kept-out", string.Empty)] = Page(null, Child("grandchild") with { IsHidden = true });

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		Toggle(cut, "kept-out");

		Assert.Contains("workflow/hubs/default/instances/grandchild", Links(cut));
		Assert.Contains("Hidden", Item(cut, "kept-out").Children[0].TextContent, StringComparison.Ordinal);
		Assert.Contains("Hidden", Item(cut, "grandchild").Children[0].TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("Hidden", Item(cut, "shown").Children[0].TextContent, StringComparison.Ordinal);
		Assert.Equal(2, cut.FindAll("[data-testid=wf-hidden-badge]").Count);
	}

	[Fact]
	public void TheTree_IsNamedAndTheArrowKeysOpenABranch()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));
		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();

		Assert.Equal("Child workflows", cut.Find("[role=tree]").GetAttribute("aria-label"));
		// The expand control is the library's and is only called "Expand"; the focused item says which instance it is.
		Assert.Contains("root", Item(cut, "root").TextContent, StringComparison.Ordinal);
		Assert.Equal("0", Item(cut, "root").GetAttribute("tabindex"));
		Item(cut, "root").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

		cut.WaitForAssertion(() => Assert.Contains("workflow/hubs/default/instances/root%3A0", Links(cut)));
		Assert.Contains("Completed", Item(cut, "root:0").Children[0].TextContent, StringComparison.Ordinal);
		Assert.NotNull(Item(cut, "root:0").Children[0].QuerySelector("svg"));
	}

	[Fact]
	public void ManyChildren_AreReadAPageAtATimeOnRequestWithoutARepeat()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page("second", Children(0, 50));
		ApiClient.ChildPages[("root", "second")] = Page("third", Children(50, 50));
		ApiClient.ChildPages[("root", "third")] = Page(null, Children(100, 20));

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		Assert.Equal(1, Reads);
		Assert.Equal("Show more (50 shown)", cut.Find("[data-testid=wf-tree-more]").TextContent);

		cut.Find("[data-testid=wf-tree-more]").Click();
		Assert.Equal(2, Reads);
		Assert.Equal("Show more (100 shown)", cut.Find("[data-testid=wf-tree-more]").TextContent);

		// The keyboard presses the item itself.
		cut.Find("[data-testid=wf-tree-more]").Closest("[role=treeitem]")!.KeyDown(new KeyboardEventArgs { Key = "Enter" });

		Assert.Equal(3, Reads);
		Assert.Equal(
			["workflow/hubs/default/instances/root", .. Enumerable.Range(0, 120).Select(static number => $"workflow/hubs/default/instances/c-{number}")],
			Links(cut));
		Assert.Empty(cut.FindAll("[data-testid=wf-tree-more]"));
	}

	[Fact]
	public void WithoutChildren_SaysSo()
	{
		Offer(true);

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");

		Assert.Contains("No child workflow has run yet.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AFailedRead_OffersToTryAgain()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = FakeWorkflowApiClient.Failed<WorkflowPageResponse>(HttpStatusCode.InternalServerError);

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		Assert.Equal("Could not load child workflows (500).", cut.Find("[data-testid=wf-tree-error] [role=alert]").TextContent);

		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));
		cut.Find("[data-testid=wf-tree-error]").Click();

		Assert.Contains("workflow/hubs/default/instances/root%3A0", Links(cut));
		Assert.DoesNotContain("Could not load", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(2, Reads);
	}

	[Fact]
	public void AFailedLaterPage_KeepsWhatWasReadAndReadsThatPageAgain()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page("next", Child("first"));
		ApiClient.ChildPages[("root", "next")] = FakeWorkflowApiClient.Failed<WorkflowPageResponse>(HttpStatusCode.InternalServerError);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		cut.Find("[data-testid=wf-tree-more]").Click();

		ApiClient.ChildPages[("root", "next")] = Page(null, Child("second"));
		cut.Find("[data-testid=wf-tree-error]").Click();

		Assert.Equal(["workflow/hubs/default/instances/root", "workflow/hubs/default/instances/first", "workflow/hubs/default/instances/second"], Links(cut));
		Assert.Equal(3, Reads);
	}

	[Fact]
	public void RenewedRoots_KeepWhatWasReadBelowThem()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));
		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");

		cut.Render(parameters => parameters.Add(node => node.Roots, [RootOf(1, "root") with { StatusLabel = "Failed" }, RootOf(2, "other")]));

		Assert.Contains("Failed", Item(cut, "root").Children[0].TextContent, StringComparison.Ordinal);
		Assert.Equal(["workflow/hubs/default/instances/root", "workflow/hubs/default/instances/root%3A0", "workflow/hubs/default/instances/other"], Links(cut));
		Assert.Equal(1, Reads);
	}

	[Fact]
	public async Task AReadThatAnswersAfterTheTreeIsGone_IsIgnored()
	{
		Offer(true);
		TaskCompletionSource<ApiResponse<WorkflowPageResponse>> held = new();
		ApiClient.ChildPagePending = held.Task;
		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();
		Toggle(cut, "root");
		Assert.NotEmpty(cut.FindAll("[aria-label='Loading child workflows']"));

		await DisposeComponentsAsync().ConfigureAwait(true);
		using ApiResponse<WorkflowPageResponse> late = Page(null, Child("late"));
		held.SetResult(late);

		Assert.Equal(1, Reads);
		Assert.Null(Renderer.UnhandledException.IsCompleted ? await Renderer.UnhandledException.ConfigureAwait(true) : null);
	}

	[Fact]
	public void WhereTheApiListsNoChildren_NoBranchCanBeOpened()
	{
		Offer(false);

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();

		Assert.Empty(cut.FindAll("[role=tree] button"));
		Assert.Null(Item(cut, "root").GetAttribute("aria-expanded"));
		Assert.Contains("workflow/hubs/default/instances/root", Links(cut));
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_LIST)]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_READ)]
	public void ForAUserWhoMayNotListOrRead_NoBranchCanBeOpened(string refused)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_CHILDREN] = true },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, policy => policy != refused, StringComparer.Ordinal),
		});

		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();

		Assert.Empty(cut.FindAll("[role=tree] button"));
		Assert.Null(Item(cut, "root").GetAttribute("aria-expanded"));
	}

	[Theory]
	[InlineData("default")]
	[InlineData("other")]
	public async Task APlainClickOnAChildAtTheTop_RecordsItAsOpenedFromThePage(string hub)
	{
		ArgumentNullException.ThrowIfNull(hub);
		Offer(true);
		Services.GetRequiredService<WorkflowHubSelection>().Select(hub);
		Trail.Arrived(hub, "page", executionId: null);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNodeOf("page", "root");

		await ClickAsync(cut, "root", new MouseEventArgs()).ConfigureAwait(true);
		Trail.Arrived(hub, "root", executionId: null);

		Assert.Equal(["page"], Ancestors());
	}

	[Fact]
	public async Task APlainClickDeeperInTheTree_RecordsTheLevelsBetween()
	{
		Offer(true);
		ApiClient.ChildPages[("root", string.Empty)] = Page(null, Child("root:0"));
		ApiClient.ChildPages[("root:0", string.Empty)] = Page(null, Child("grandchild"));
		Trail.Arrived("default", "page", executionId: null);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNodeOf("page", "root");
		Toggle(cut, "root");
		Toggle(cut, "root:0");

		await ClickAsync(cut, "grandchild", new MouseEventArgs()).ConfigureAwait(true);
		Trail.Arrived("default", "grandchild", executionId: null);

		Assert.Equal(["page", "root", "root:0"], Ancestors());
		// The names are those the tree shows; an execution is only ever the one an address named.
		Assert.Equal(["Order", "Ship"], Trail.Ancestors.Skip(1).Select(static entry => entry.Name));
		Assert.All(Trail.Ancestors, static entry => Assert.Null(entry.ExecutionId));
		// And the child clicked carries its name too, as the next walk from it shows.
		Trail.Opened("default", "grandchild", [], new TrailEntry("further", Name: null, ExecutionId: null));
		Trail.Arrived("default", "further", executionId: null);
		Assert.Equal("Ship", Trail.Ancestors[^1].Name);
	}

	[Theory]
	[InlineData(0, true, false, false, false)]
	[InlineData(0, false, true, false, false)]
	[InlineData(0, false, false, true, false)]
	[InlineData(0, false, false, false, true)]
	[InlineData(1, false, false, false, false)]
	[InlineData(2, false, false, false, false)]
	public async Task AClickThatOpensTheChildElsewhere_RecordsNothing(int button, bool ctrl, bool meta, bool shift, bool alt)
	{
		Offer(true);
		Trail.Arrived("default", "page", executionId: null);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNodeOf("page", "root");

		await ClickAsync(cut, "root", new MouseEventArgs { Button = button, CtrlKey = ctrl, MetaKey = meta, ShiftKey = shift, AltKey = alt }).ConfigureAwait(true);
		Trail.Arrived("default", "root", executionId: null);

		Assert.Empty(Ancestors());
	}

	[Fact]
	public async Task AChildWithoutAPageOfItsOwn_IsNotRecorded()
	{
		// Its link leads to the filtered list, so no page would ever answer the click.
		Offer(true);
		Trail.Arrived("default", "page", executionId: null);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNodeOf("page", "a/../b");

		await ClickAsync(cut, "a/../b", new MouseEventArgs()).ConfigureAwait(true);
		Trail.Arrived("default", "a/../b", executionId: null);

		Assert.Empty(Ancestors());
	}

	[Fact]
	public async Task ATreeThatIsNotToldWhoseChildrenItShows_RecordsNothing()
	{
		Offer(true);
		Trail.Arrived("default", "page", executionId: null);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNode();

		await ClickAsync(cut, "root", new MouseEventArgs()).ConfigureAwait(true);
		Trail.Arrived("default", "root", executionId: null);

		Assert.Empty(Ancestors());
	}

	[Fact]
	public void TheLinks_StayPlainAnchors()
	{
		Offer(true);
		IRenderedComponent<ChildWorkflowNode> cut = RenderNodeOf("page", "root");

		IElement anchor = Item(cut, "root").Children[0].QuerySelector("a")!;
		Assert.Equal("workflow/hubs/default/instances/root", anchor.GetAttribute("href"));

		// Nothing on the way of the click asks the browser to cancel it: it navigates as an anchor does.
		for (IElement? element = anchor; element is not null; element = element.ParentElement)
		{
			Assert.DoesNotContain(element.Attributes, static attribute => attribute.Name.EndsWith("onclick:preventdefault", StringComparison.OrdinalIgnoreCase));
		}

		Assert.DoesNotContain(anchor.Attributes, static attribute => attribute.Name.EndsWith("onclick:stoppropagation", StringComparison.OrdinalIgnoreCase));
	}

	private WorkflowTrail Trail => Services.GetRequiredService<WorkflowTrail>();

	private string[] Ancestors() => [.. Trail.Ancestors.Select(static entry => entry.InstanceId)];

	private IRenderedComponent<ChildWorkflowNode> RenderNodeOf(string parentInstanceId, string instanceId)
		=> Render<ChildWorkflowNode>(parameters => parameters
			.Add(node => node.ParentInstanceId, parentInstanceId)
			.Add(node => node.Roots, [RootOf(1, instanceId)]));

	private static Task ClickAsync(IRenderedComponent<ChildWorkflowNode> cut, string instanceId, MouseEventArgs click)
		=> Item(cut, instanceId).Children[0].QuerySelector("a")!.ClickAsync(click);

	private static WorkflowInstanceResponse[] Children(int first, int count)
		=> [.. Enumerable.Range(first, count).Select(static number => Child($"c-{number}"))];

	private void Offer(bool children)
		=> ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_CHILDREN] = children },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
		});

	private IRenderedComponent<ChildWorkflowNode> RenderNode()
		=> Render<ChildWorkflowNode>(parameters => parameters.Add(node => node.Roots, [RootOf(1, "root")]));

	private static ChildWorkflowNode.Root RootOf(long key, string instanceId)
		=> new(key, instanceId, "Order", "Completed", UiTone.Success, UiIcons.NODE_COMPLETED);

	// The item of the tree that links to an instance.
	private static IElement Item(IRenderedComponent<ChildWorkflowNode> cut, string instanceId)
		=> cut.FindAll("[role=treeitem]").Single(item => item.Children[0].QuerySelector("a")?.TextContent == instanceId);

	private static void Toggle(IRenderedComponent<ChildWorkflowNode> cut, string instanceId)
		=> Item(cut, instanceId).Children[0].QuerySelector("button")!.Click();

	private static IEnumerable<string> Links(IRenderedComponent<ChildWorkflowNode> cut)
		=> cut.FindAll("[role=tree] a").Select(static link => link.GetAttribute("href")!);

	private int Reads => ApiClient.Calls.Count(static call => call.StartsWith("children:", StringComparison.Ordinal));

	private static ApiResponse<WorkflowPageResponse> Page(string? continuationToken, params WorkflowInstanceResponse[] children)
		=> FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = children, ContinuationToken = continuationToken });

	private static WorkflowInstanceResponse Child(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = "e-" + instanceId,
		Name = "Ship",
		Status = "Completed",
		CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		LastUpdatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
	};
}
