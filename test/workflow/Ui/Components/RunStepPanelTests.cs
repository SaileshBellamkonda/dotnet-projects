// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>Covers <see cref="RunStepPanel"/>: what it shows of the node it is given.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunStepPanelTests : WorkflowUiTestContext
{
	[Fact]
	public void WithoutANode_ShowsNoPayload()
	{
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>();

		Assert.Contains("Select a step to see its input and output.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".ui-json"));
	}

	[Fact]
	public void AStep_ShowsItsDetailsAndPayloads()
	{
		RunGraphNode node = Step(RunGraphNodeState.Completed) with { Version = "2", Input = "{\"sku\":\"A1\"}", Output = "not json" };

		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters.Add(panel => panel.Node, node));

		Assert.Equal("Charge", cut.Find("h3").TextContent);
		Assert.Contains("Version", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("sku", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal);
		Assert.Equal("not json", cut.Find(".wf-step-output .ui-json-plain").TextContent);
	}

	[Fact]
	public void AFailedStep_ShowsItsFailureAndItsCause()
	{
		RunGraphNode node = Step(RunGraphNodeState.Failed) with
		{
			Failure = new RunGraphFailure
			{
				ErrorType = "System.TimeoutException",
				ErrorMessage = "The call timed out.",
				StackTrace = "at Charge()",
				InnerFailure = new RunGraphFailure { ErrorType = "System.IO.IOException" },
			},
		};

		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters.Add(panel => panel.Node, node));

		string failure = cut.Find(".wf-step-failure").TextContent;
		Assert.Contains("System.TimeoutException", failure, StringComparison.Ordinal);
		Assert.Contains("The call timed out.", failure, StringComparison.Ordinal);
		Assert.Contains("Caused by", failure, StringComparison.Ordinal);
		Assert.Contains("System.IO.IOException", failure, StringComparison.Ordinal);
		Assert.Equal("at Charge()", cut.Find(".wf-step-stack").TextContent);
		Assert.Contains("No output: it failed.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AnUnrecordedOutcome_IsSaidToBeNotRecorded()
	{
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters.Add(panel => panel.Node, Step(RunGraphNodeState.NotRecorded)));

		Assert.Contains("Not recorded", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("The outcome is not recorded.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WhileLoading_ShowsNoPayload()
	{
		RunGraphNode node = Step(RunGraphNodeState.Completed) with { Input = "1" };

		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, node)
			.Add(panel => panel.Loading, true));

		Assert.Empty(cut.FindAll(".ui-json"));
		Assert.Contains("Loading step details", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AContinuedAsNewNode_ShowsTheNextExecutionAndItsInputAsOutput()
	{
		RunGraphNode node = new()
		{
			Id = RunGraph.END_NODE_ID,
			Kind = RunGraphNodeKind.ContinuedAsNew,
			State = RunGraphNodeState.ContinuedAsNew,
			NextExecutionId = "e2",
		};
		WorkflowInstanceResponse next = new()
		{
			InstanceId = "i-1",
			ExecutionId = "e2",
			Name = "Sample",
			Status = "Running",
			Input = "{\"count\":3}",
			CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
			LastUpdatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		};

		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, node)
			.Add(panel => panel.NextExecution, next)
			.Add(panel => panel.NextExecutionHref, "workflows/i-1?execution=e2"));

		Assert.Contains("e2", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Running", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("2026-01-02T03:04:05.0000000+00:00", cut.Find("time").GetAttribute("datetime"));
		Assert.Contains("count", cut.Find(".wf-step-output").TextContent, StringComparison.Ordinal);
		Assert.Equal("workflows/i-1?execution=e2", cut.Find("a").GetAttribute("href"));
		Assert.Empty(cut.FindAll(".wf-step-input"));
	}

	[Fact]
	public void TheActions_AreOfferedByNameWhereTheHostListens()
	{
		int closed = 0;
		int reruns = 0;
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, Step(RunGraphNodeState.Completed))
			.Add(panel => panel.OnClose, () => closed++)
			.Add(panel => panel.OnRerun, () => reruns++));

		cut.Find("[aria-label='Close step details']").Click();
		cut.Find("[data-testid=wf-step-rerun]").Click();

		Assert.Equal(1, closed);
		Assert.Equal(1, reruns);
	}

	[Fact]
	public void ADisabledRerun_DoesNothingWhenPressed()
	{
		int reruns = 0;
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, Step(RunGraphNodeState.Completed))
			.Add(panel => panel.OnRerun, () => reruns++)
			.Add(panel => panel.RerunDisabled, true));

		Assert.True(cut.Find("[data-testid=wf-step-rerun]").HasAttribute("disabled"));
		cut.Find("[data-testid=wf-step-rerun]").Click();

		Assert.Equal(0, reruns);
	}

	[Fact]
	public async Task APlainClickOnTheTarget_TellsTheHost_AndTheLinkStaysAPlainAnchor()
	{
		List<MouseEventArgs> opened = [];
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, Child())
			.Add(panel => panel.TargetInstanceHref, "workflow/hubs/default/instances/order-42%3A0")
			.Add(panel => panel.OnTargetOpened, args => opened.Add(args)));

		await cut.Find("a").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Assert.Single(opened);
		IElement anchor = cut.Find("a");
		Assert.Equal("workflow/hubs/default/instances/order-42%3A0", anchor.GetAttribute("href"));
		Assert.Equal("order-42:0", anchor.TextContent);
		for (IElement? element = anchor; element is not null; element = element.ParentElement)
		{
			Assert.DoesNotContain(element.Attributes, static attribute => attribute.Name.EndsWith("onclick:preventdefault", StringComparison.OrdinalIgnoreCase));
		}
	}

	[Theory]
	[InlineData(0, true, false, false, false)]
	[InlineData(0, false, true, false, false)]
	[InlineData(0, false, false, true, false)]
	[InlineData(0, false, false, false, true)]
	[InlineData(1, false, false, false, false)]
	[InlineData(2, false, false, false, false)]
	public async Task AClickThatOpensTheTargetElsewhere_TellsNothing(int button, bool ctrl, bool meta, bool shift, bool alt)
	{
		int opened = 0;
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, Child())
			.Add(panel => panel.TargetInstanceHref, "workflow/hubs/default/instances/order-42%3A0")
			.Add(panel => panel.OnTargetOpened, () => opened++));

		await cut.Find("a").ClickAsync(new MouseEventArgs { Button = button, CtrlKey = ctrl, MetaKey = meta, ShiftKey = shift, AltKey = alt }).ConfigureAwait(true);

		Assert.Equal(0, opened);
	}

	[Fact]
	public void TheNextExecution_IsNoChild_AndItsLinkTellsNothing()
	{
		IRenderedComponent<RunStepPanel> cut = Render<RunStepPanel>(parameters => parameters
			.Add(panel => panel.Node, Step(RunGraphNodeState.Completed) with { Kind = RunGraphNodeKind.ContinuedAsNew })
			.Add(panel => panel.NextExecution, new WorkflowInstanceResponse
			{
				InstanceId = "i-1",
				ExecutionId = "e-2",
				Name = "Order",
				Status = "Running",
				CreatedTime = DateTimeOffset.UtcNow,
				LastUpdatedTime = DateTimeOffset.UtcNow,
			})
			.Add(panel => panel.NextExecutionHref, "workflow/hubs/default/instances/i-1?execution=e-2")
			.Add(panel => panel.OnTargetOpened, () => { }));

		IElement anchor = Assert.Single(cut.FindAll("a"));
		Assert.DoesNotContain(anchor.Attributes, static attribute => attribute.Name.StartsWith("blazor:onclick", StringComparison.Ordinal));
	}

	private static RunGraphNode Child() => new()
	{
		Id = 0,
		Kind = RunGraphNodeKind.SubWorkflow,
		State = RunGraphNodeState.Completed,
		Name = "Ship",
		TargetInstanceId = "order-42:0",
	};

	private static RunGraphNode Step(RunGraphNodeState state) => new()
	{
		Id = 2,
		Kind = RunGraphNodeKind.Step,
		State = state,
		Name = "Charge",
	};
}
