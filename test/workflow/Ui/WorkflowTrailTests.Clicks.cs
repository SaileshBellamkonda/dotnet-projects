// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowTrailTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AChildOpenedFromAPage_IsAppendedToItsTrail_InWhicheverOrderTheTwoAreSeen(bool clickFirst)
	{
		WorkflowTrail trail = Walked("a", "b");
		trail.SetName(HUB, "b", "Parent");

		Open(trail, clickFirst, HUB, () => trail.Opened(HUB, "b", [], Entry("c", "Child")), "c");

		Assert.Equal(["a", "b"], Ids(trail));
		Assert.Equal("Parent", trail.Ancestors[1].Name);
		// The child has the name the link gave it, which shows once the walk goes on.
		Follow(trail, "c", "d");
		Assert.Equal("Child", trail.Ancestors[2].Name);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AGrandchildOpenedInTheTree_AddsTheLevelsBetween(bool clickFirst)
	{
		WorkflowTrail trail = Walked("a");

		Open(trail, clickFirst, HUB, () => trail.Opened(HUB, "a", [Entry("b", "Middle"), Entry("c")], Entry("d")), "d");

		Assert.Equal(["a", "b", "c"], Ids(trail));
		Assert.Equal("Middle", trail.Ancestors[1].Name);
		Assert.Null(trail.Ancestors[1].ExecutionId);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AChildThatIsAlreadyOnTheTrail_GivesTheSameTrailInBothOrders(bool clickFirst)
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		// A recursion: the link of c leads to b again.
		Open(trail, clickFirst, HUB, () => trail.Opened(HUB, "c", [], Entry("b")), "b");

		Assert.Equal(["a"], Ids(trail));
		// What lay ahead is gone in both: Back to c, which the link was on, is a page of its own now.
		trail.Arrived(HUB, "c", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheExecutionOfTheArrival_IsKeptWithTheChild_InBothOrders(bool clickFirst)
	{
		WorkflowTrail trail = Walked("a");

		Open(trail, clickFirst, HUB, () => trail.Opened(HUB, "a", [], Entry("b")), "b", "e-7");
		Follow(trail, "b", "c");

		Assert.Equal("e-7", trail.Ancestors[1].ExecutionId);
	}

	[Fact]
	public void AClickForAnotherWorkflow_IsDroppedByTheArrival()
	{
		WorkflowTrail trail = Walked("a", "b");
		trail.Opened(HUB, "b", [], Entry("c"));

		trail.Arrived(HUB, "x", executionId: null);

		Assert.Empty(trail.Ancestors);
		// And it is gone for good: the same page later is not appended by it.
		trail.Arrived(HUB, "c", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AClickOnAPageThatIsNotTheShownOne_IsDropped(bool clickFirst)
	{
		WorkflowTrail trail = Walked("a", "b");

		Open(trail, clickFirst, HUB, () => trail.Opened(HUB, "a", [], Entry("c")), "c");

		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void AClickThatComesAfterTheNextArrival_RepairsNothing()
	{
		WorkflowTrail trail = Walked("a", "b");
		trail.Arrived(HUB, "c", executionId: null);
		trail.Arrived(HUB, "d", executionId: null);

		trail.Opened(HUB, "b", [], Entry("c"));

		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void APageThatIsShownAgain_DoesNotForgetTheTrailItWasReachedBy()
	{
		// The page tells its arrival again when its address names another execution, before the click that led to it is seen.
		WorkflowTrail trail = Walked("a");
		trail.Arrived(HUB, "b", executionId: null);
		trail.Arrived(HUB, "b", "e-2");

		trail.Opened(HUB, "a", [], Entry("b"));

		Assert.Equal(["a"], Ids(trail));
		Follow(trail, "b", "c");
		Assert.Equal("e-2", trail.Ancestors[1].ExecutionId);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("e-2")]
	public void AClickIsKept_WhenThePageItIsOnIsToldAgainBeforeTheChildArrives(string? executionId)
	{
		WorkflowTrail trail = Walked("a", "b");
		trail.Opened(HUB, "b", [], Entry("c"));

		trail.Arrived(HUB, "b", executionId);
		trail.Arrived(HUB, "c", executionId: null);

		Assert.Equal(["a", "b"], Ids(trail));
		Assert.Equal(executionId, trail.Ancestors[1].ExecutionId);
	}

	public static TheoryData<string> LeaveOrders => ["click, leave, arrive", "click, arrive, leave", "arrive, leave, click",
		"arrive, click, leave", "leave, click, arrive", "leave, arrive, click"];

	[Theory]
	[MemberData(nameof(LeaveOrders))]
	public void TheDisposalOfThePageTheLinkWasOn_LosesNothing_WhereverItFalls(string order)
	{
		ArgumentNullException.ThrowIfNull(order);
		WorkflowTrail trail = Walked("a", "b");

		foreach (string step in order.Split(", "))
		{
			switch (step)
			{
				case "click":
					trail.Opened(HUB, "b", [], Entry("c"));
					break;
				case "leave":
					trail.Leave(HUB, "b");
					break;
				default:
					trail.Arrived(HUB, "c", executionId: null);
					break;
			}
		}

		Assert.Equal(["a", "b"], Ids(trail));
	}

	[Theory]
	[InlineData("a")]
	[InlineData("b")]
	[InlineData("x")]
	public void AfterLeaving_AnArrivalThatNoClickAnnounced_StartsANewTrail(string instanceId)
	{
		ArgumentNullException.ThrowIfNull(instanceId);
		WorkflowTrail trail = Walked("a", "b");

		trail.Leave(HUB, "b");
		trail.Arrived(HUB, instanceId, executionId: null);

		Assert.Empty(trail.Ancestors);
		trail.Arrived(HUB, instanceId == "a" ? "b" : "a", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Theory]
	[InlineData(0, false, false, false, false, true)]
	[InlineData(0, true, false, false, false, false)]
	[InlineData(0, false, true, false, false, false)]
	[InlineData(0, false, false, true, false, false)]
	[InlineData(0, false, false, false, true, false)]
	[InlineData(1, false, false, false, false, false)]
	[InlineData(2, false, false, false, false, false)]
	[InlineData(3, false, false, false, false, false)]
	[InlineData(4, false, false, false, false, false)]
	public void OnlyAPlainClickOfTheMainButton_IsAPlainLeftClick(int button, bool ctrl, bool meta, bool shift, bool alt, bool plain)
		=> Assert.Equal(plain, WorkflowTrail.IsPlainLeftClick(new MouseEventArgs { Button = button, CtrlKey = ctrl, MetaKey = meta, ShiftKey = shift, AltKey = alt }));

	[Fact]
	public void TheModuleHoldsOneTrailPerScope()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope tab = provider.CreateScope();
		using IServiceScope other = provider.CreateScope();

		WorkflowTrail trail = tab.ServiceProvider.GetRequiredService<WorkflowTrail>();

		Assert.Same(trail, tab.ServiceProvider.GetRequiredService<WorkflowTrail>());
		Assert.NotSame(trail, other.ServiceProvider.GetRequiredService<WorkflowTrail>());
	}
}
