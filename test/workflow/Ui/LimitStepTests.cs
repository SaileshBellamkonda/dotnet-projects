// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Ui.History;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the limit and fairness key of a step, which history records, the waiting state the step queue reports, and the
/// key field of the start form, which is offered only where the API says callers may set it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LimitStepTests : WorkflowUiTestContext
{
	[Fact]
	public void AStepScheduledUnderALimit_CarriesItsNameAndKeys()
	{
		RunGraph graph = RunGraphBuilder.Build(History());

		RunGraphNode node = Assert.Single(graph.Nodes, static node => node.Kind == RunGraphNodeKind.Step);
		Assert.Equal(("mail", "smtp", "tenant-a"), (node.LimitName, node.LimitKey, node.FairnessKey));
		Assert.Contains("Key tenant-a", RunGraphText.Detail(node), StringComparison.Ordinal);
		Assert.EndsWith("fairness key tenant-a", RunGraphText.AccessibleName(node), StringComparison.Ordinal);
	}

	[Fact]
	public void AWaitingStep_IsNotShownAsRunning()
	{
		RunGraph graph = RunGraphStepStates.Apply(
			RunGraphBuilder.Build(History()),
			[new WorkflowPendingStepResponse { Name = "Send", TaskId = 0, State = "Waiting" }]);

		RunGraphNode node = Assert.Single(graph.Nodes, static node => node.Kind == RunGraphNodeKind.Step);
		Assert.Equal(RunGraphNodeState.Waiting, node.State);
		Assert.Equal("Waiting", RunGraphText.StateLabel(node));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TheStartForm_TakesAKeyOnlyWhereCallersMaySetIt(bool callerKeys)
	{
		OfferFeatures(callerKeys ? [WorkflowApiFeatureNames.WORKFLOW_FAIRNESS_KEY] : []);
		ApiClient.StartWorkflowResponse = FakeWorkflowApiClient.Ok(new StartWorkflowResponse { InstanceId = "i-1", ExecutionId = "e-1" });
		IRenderedComponent<StartWorkflowPage> cut = Render<StartWorkflowPage>();
		cut.WaitForElement("[data-testid=wf-start-name]");

		Assert.Equal(callerKeys, cut.FindAll("[data-testid=wf-start-fairness-key]").Count == 1);
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);

		if (callerKeys)
		{
			await cut.Find("[data-testid=wf-start-fairness-key]").InputAsync("tenant-a").ConfigureAwait(true);
		}

		await cut.Find("[data-testid=wf-start-submit]").ClickAsync(new()).ConfigureAwait(true);

		Assert.Equal(callerKeys ? "tenant-a" : null, ApiClient.LastStartWorkflowRequest!.FairnessKey);
	}

	private static IReadOnlyList<WorkflowHistoryEventResponse> History()
	{
		JsonObject step = RunGraphFixtures.Step(0, "Send");
		step["limit"] = new JsonObject { ["name"] = "mail", ["key"] = "smtp" };
		step["fairnessKey"] = "tenant-a";

		return RunGraphFixtures.History(RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}"), step);
	}
}
