// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Tests for the trail of workflows a user walked: which ancestors each arrival gives.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowTrailTests
{
	private const string HUB = "default";

	[Fact]
	public void ADirectArrival_GivesAPageAlone()
	{
		WorkflowTrail trail = new();

		trail.Arrived(HUB, "a", executionId: null);

		Assert.Empty(trail.Ancestors);
		Assert.False(trail.Truncated);
	}

	[Fact]
	public void AWorkflowNotInTheTrail_StartsANewOne()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		trail.Arrived(HUB, "x", executionId: null);

		Assert.Empty(trail.Ancestors);
		// What was walked is gone: arriving at an old page of it starts over too.
		trail.Arrived(HUB, "b", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void BackAndForward_MoveWithinTheTrail_AndKeepWhatLiesAhead()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		trail.Arrived(HUB, "b", executionId: null);
		Assert.Equal(["a"], Ids(trail));
		trail.Arrived(HUB, "a", executionId: null);
		Assert.Empty(trail.Ancestors);
		trail.Arrived(HUB, "b", executionId: null);
		Assert.Equal(["a"], Ids(trail));
		trail.Arrived(HUB, "c", executionId: null);
		Assert.Equal(["a", "b"], Ids(trail));
	}

	[Fact]
	public void ACrumbToTheRoot_EndsTheBreadcrumbAtIt()
	{
		WorkflowTrail trail = Walked("a", "b", "c", "d");

		trail.Arrived(HUB, "a", executionId: null);

		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void ALinkFollowedFromAPageThatIsNotTheLast_DropsWhatLayAhead()
	{
		WorkflowTrail trail = Walked("a", "b", "c");
		trail.Arrived(HUB, "a", executionId: null);

		Follow(trail, "a", "x");

		Assert.Equal(["a"], Ids(trail));
		trail.Arrived(HUB, "b", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void AWorkflowIsNeverInTheTrailTwice()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		// The same workflow again, by id, as a recursion would give: the trail is cut back to before it.
		Follow(trail, "c", "b", "d");

		Assert.Equal(["a"], Ids(trail));
	}

	[Fact]
	public void TheSameNameAtSeveralLevels_IsNotARepetition()
	{
		WorkflowTrail trail = new();
		trail.Arrived(HUB, "a", executionId: null);
		trail.SetName(HUB, "a", "Order");
		trail.Opened(HUB, "a", [Entry("b", "Order")], Entry("c", "Order"));
		trail.Arrived(HUB, "c", executionId: null);

		Assert.Equal(["a", "b"], Ids(trail));
		Assert.Equal(["Order", "Order"], trail.Ancestors.Select(static entry => entry.Name));
	}

	[Fact]
	public void TheExecutionOfAnArrival_ReplacesTheOneOfThePage()
	{
		WorkflowTrail trail = new();
		trail.Arrived(HUB, "a", "e-1");
		Follow(trail, "a", "b");

		// Back to a at another execution of it, and at one the address does not name.
		trail.Arrived(HUB, "a", "e-2");
		trail.Arrived(HUB, "b", executionId: null);
		Assert.Equal("e-2", Assert.Single(trail.Ancestors).ExecutionId);

		trail.Arrived(HUB, "a", executionId: null);
		trail.Arrived(HUB, "b", executionId: null);
		Assert.Null(Assert.Single(trail.Ancestors).ExecutionId);
	}

	[Fact]
	public void TheSameIdInAnotherHub_IsAnotherWorkflow()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		trail.Arrived("other", "b", executionId: null);

		Assert.Empty(trail.Ancestors);
		// And the trail of the first hub is gone with it.
		trail.Arrived(HUB, "c", executionId: null);
		Assert.Empty(trail.Ancestors);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ALink_NeverLeadsFromOneHubIntoAnother(bool clickFirst)
	{
		// A click of the page of a hub, and the arrival of a page of the same ids in another.
		WorkflowTrail trail = Walked("a", "b");

		Open(trail, clickFirst, "other", () => trail.Opened(HUB, "b", [], Entry("c")), "c");

		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void AClickOfAnotherHubThanTheTrail_IsDropped()
	{
		WorkflowTrail trail = Walked("a", "b");

		trail.Opened("other", "b", [], Entry("c"));
		trail.Arrived(HUB, "c", executionId: null);

		Assert.Empty(trail.Ancestors);
	}

	[Fact]
	public void LeavingTheShownPage_ForgetsTheTrail()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		trail.Leave(HUB, "c");
		Assert.Empty(trail.Ancestors);
		trail.Arrived(HUB, "b", executionId: null);

		Assert.Empty(trail.Ancestors);
	}

	[Theory]
	[InlineData(HUB, "a")]
	[InlineData("other", "c")]
	[InlineData("other", "b")]
	public void LeavingAPageThatIsNotTheShownOne_KeepsTheTrail(string hub, string instanceId)
	{
		ArgumentNullException.ThrowIfNull(hub);
		ArgumentNullException.ThrowIfNull(instanceId);
		WorkflowTrail trail = Walked("a", "b", "c");

		// The page of a hub that is left is disposed after the page of the next one has arrived.
		trail.Leave(hub, instanceId);

		Assert.Equal(["a", "b"], Ids(trail));
	}

	[Fact]
	public void OverTheCap_TheOldestAfterTheRootAreDropped_AndTheTrailSaysSo()
	{
		string[] walked = [.. Enumerable.Range(0, WorkflowTrail.MAXIMUM_ENTRIES + 3).Select(static index => $"w{index}")];
		WorkflowTrail trail = Walked([.. walked.Take(WorkflowTrail.MAXIMUM_ENTRIES)]);
		Assert.False(trail.Truncated);
		Assert.Equal(WorkflowTrail.MAXIMUM_ENTRIES - 1, trail.Ancestors.Count);

		// One link that passes three levels at once.
		Follow(trail, walked[WorkflowTrail.MAXIMUM_ENTRIES - 1], walked[^1], walked[WorkflowTrail.MAXIMUM_ENTRIES..^1]);

		Assert.True(trail.Truncated);
		Assert.Equal(["w0", .. walked.Skip(4).SkipLast(1)], Ids(trail));
		Assert.Equal(32, WorkflowTrail.MAXIMUM_ENTRIES);
	}

	[Fact]
	public void TheMarker_IsGivenOnlyWhereTheDroppedPagesWouldStand()
	{
		WorkflowTrail trail = Overfull();

		// At the root there is nothing before the page, so nothing is left out; further down there is again.
		trail.Arrived(HUB, "w0", executionId: null);
		Assert.False(trail.Truncated);
		trail.Arrived(HUB, "w5", executionId: null);
		Assert.True(trail.Truncated);

		// Following another link from the root leaves no gap.
		trail.Arrived(HUB, "w0", executionId: null);
		Follow(trail, "w0", "x");
		Follow(trail, "x", "y");
		Assert.False(trail.Truncated);
		Assert.Equal(["w0", "x"], Ids(trail));
	}

	[Fact]
	public void ANewTrailOrLeaving_ClearsTheMarker()
	{
		WorkflowTrail another = Overfull();
		another.Arrived(HUB, "x", executionId: null);
		Follow(another, "x", "y");
		Assert.False(another.Truncated);

		WorkflowTrail left = Overfull();
		left.Leave(HUB, $"w{WorkflowTrail.MAXIMUM_ENTRIES + 2}");
		Assert.False(left.Truncated);
		left.Arrived(HUB, "a", executionId: null);
		Follow(left, "a", "b");
		Assert.False(left.Truncated);

		WorkflowTrail otherHub = Overfull();
		otherHub.Arrived("other", "a", executionId: null);
		otherHub.Opened("other", "a", [], Entry("b"));
		otherHub.Arrived("other", "b", executionId: null);
		Assert.False(otherHub.Truncated);
	}

	[Fact]
	public void ANameReadLater_IsShownOnTheCrumbOfItsPage()
	{
		WorkflowTrail trail = Walked("a", "b", "c");

		trail.SetName(HUB, "a", "Order");

		Assert.Equal(["Order", null], trail.Ancestors.Select(static entry => entry.Name));
		// A page that is moved to again keeps its name.
		trail.Arrived(HUB, "a", executionId: null);
		trail.Arrived(HUB, "c", executionId: null);
		Assert.Equal("Order", trail.Ancestors[0].Name);
	}

	[Theory]
	[InlineData(HUB, "unknown")]
	[InlineData("other", "a")]
	public void ANameForAPageThatIsNotInTheTrail_IsIgnored(string hub, string instanceId)
	{
		ArgumentNullException.ThrowIfNull(hub);
		ArgumentNullException.ThrowIfNull(instanceId);
		WorkflowTrail trail = Walked("a", "b");
		int changes = Count(trail);

		trail.SetName(hub, instanceId, "Order");

		Assert.Null(Assert.Single(trail.Ancestors).Name);
		Assert.Equal(changes, Count(trail));
	}

	[Fact]
	public void Changed_IsRaisedOnceForEveryChange_AndNotWithoutOne()
	{
		WorkflowTrail trail = new();
		int changes = 0;
		trail.Changed += (_, _) => changes++;
		void Expect(int expected, Action act)
		{
			changes = 0;
			act();
			Assert.Equal(expected, changes);
		}

		Expect(0, () => trail.Leave(HUB, "a"));
		Expect(1, () => trail.Arrived(HUB, "a", executionId: null));
		Expect(0, () => trail.Arrived(HUB, "a", executionId: null));
		Expect(1, () => trail.Arrived(HUB, "a", "e-1"));
		// A click alone changes nothing; the arrival it announces does.
		Expect(0, () => trail.Opened(HUB, "a", [], Entry("b")));
		Expect(1, () => trail.Arrived(HUB, "b", executionId: null));
		// The other order: the arrival, then the click that explains it.
		Expect(1, () => trail.Arrived(HUB, "c", executionId: null));
		Expect(1, () => trail.Opened(HUB, "b", [], Entry("c")));
		Expect(0, () => trail.Opened(HUB, "b", [], Entry("c")));
		Expect(1, () => trail.Arrived(HUB, "b", executionId: null));
		Expect(1, () => trail.SetName(HUB, "a", "Order"));
		Expect(0, () => trail.SetName(HUB, "a", "Order"));
		Expect(0, () => trail.Leave(HUB, "a"));
		Expect(1, () => trail.Leave(HUB, "b"));
		Expect(0, () => trail.Leave(HUB, "b"));
	}

	[Fact]
	public void TheAncestors_AreASnapshot()
	{
		WorkflowTrail trail = Walked("a", "b");
		IReadOnlyList<TrailEntry> before = trail.Ancestors;

		trail.Arrived(HUB, "x", executionId: null);

		Assert.Equal("a", Assert.Single(before).InstanceId);
	}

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

	private static TrailEntry Entry(string instanceId, string? name = null, string? executionId = null) => new(instanceId, name, executionId);

	// A trail as the links the user followed leave it: the last page is the one shown.
	private static WorkflowTrail Walked(params string[] instanceIds)
	{
		WorkflowTrail trail = new();
		trail.Arrived(HUB, instanceIds[0], executionId: null);

		for (int index = 1; index < instanceIds.Length; index++)
		{
			Follow(trail, instanceIds[index - 1], instanceIds[index]);
		}

		return trail;
	}

	// A link of a page that is followed to a child, through the levels between.
	private static void Follow(WorkflowTrail trail, string from, string child, params string[] between)
	{
		trail.Opened(HUB, from, [.. between.Select(static id => Entry(id))], Entry(child));
		trail.Arrived(HUB, child, executionId: null);
	}

	// The click and the arrival it leads to, in the order asked for: the framework promises neither.
	private static void Open(WorkflowTrail trail, bool clickFirst, string arrivalHub, Action click, string child, string? executionId = null)
	{
		if (clickFirst)
		{
			click();
		}

		trail.Arrived(arrivalHub, child, executionId);

		if (!clickFirst)
		{
			click();
		}
	}

	private static WorkflowTrail Overfull() => Walked([.. Enumerable.Range(0, WorkflowTrail.MAXIMUM_ENTRIES + 3).Select(static index => $"w{index}")]);

	private static int Count(WorkflowTrail trail) => trail.Ancestors.Count;

	private static string[] Ids(WorkflowTrail trail) => [.. trail.Ancestors.Select(static entry => entry.InstanceId)];
}
