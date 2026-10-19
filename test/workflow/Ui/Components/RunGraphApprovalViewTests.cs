// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Workflow.Ui.History.RunGraphFixtures;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Covers how the run graph and the step panel show an approval. This test project does not reference the approval
/// inbox, so these also show that the graph needs no inbox to show approvals.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphApprovalViewTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData(null, "Approval finance, pending", "wf-state--waiting")]
	[InlineData("Approve", "Approval finance, approved", "wf-state--approved")]
	[InlineData("Deny", "Approval finance, denied", "wf-state--denied")]
	[InlineData("TimeOut", "Approval finance, timed out", "wf-state--timed-out")]
	public void AnApprovalNode_IsNamedByItsGroupAndState(string? decision, string name, string stateClass)
	{
		JsonObject[] records = decision is null
			? [Turn(), Started("{}"), ApprovalRequested(0, "a1")]
			: [Turn(), Started("{}"), ApprovalRequested(0, "a1"), Turn(), ApprovalResolved(0, "a1", decision)];

		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.History(records), "Running")));

		Assert.Equal(name, cut.Find("[data-flow-node]:has(.wf-graph-node--approval)").GetAttribute("aria-label"));
		Assert.Contains(stateClass, cut.Find(".wf-graph-node--approval").ClassList);
		Assert.Contains("Pay invoice 42?", cut.Find(".wf-graph-node--approval .wf-graph-preview").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void AWithdrawnApprovalNode_ReadsAsCanceled()
	{
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(
				RunGraphFixtures.History(Turn(), Started("{}"), ApprovalRequested(0, "a1"), Turn(), ApprovalCanceled(1, 0, "a1")),
				"Running")));

		Assert.Equal("Approval finance, canceled", cut.Find("[data-flow-node]:has(.wf-graph-node--approval)").GetAttribute("aria-label"));
	}

	[Fact]
	public void TheStepPanel_ShowsTheDescriptionAsTextAndTheReason()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			Turn(),
			Started("{}"),
			ApprovalRequested(0, "a1", description: "<b>Pay</b>"),
			Turn(),
			ApprovalResolved(0, "a1", "Deny", reason: "Over budget", decidedBy: "alice")), "Running");

		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters.Add(panel => panel.Node, graph.Nodes[1]));

		Assert.Equal("<b>Pay</b>", cut.Find(".wf-step-description").TextContent);
		Assert.Empty(cut.FindAll(".wf-step-description b"));
		Assert.Equal("Over budget", cut.Find(".wf-step-reason").TextContent);
		Assert.Contains("Denied", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Group", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("alice", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Expires", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-step-input"));
		Assert.Empty(cut.FindAll(".wf-step-output"));
	}
}
