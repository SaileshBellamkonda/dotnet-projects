// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Covers <see cref="HistoryDelta"/>: events that follow what is held are joined to it, and anything else is refused.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HistoryDeltaTests
{
	[Fact]
	public void EventsThatFollow_AreAppended()
	{
		IReadOnlyList<WorkflowHistoryEventResponse>? joined = HistoryDelta.TryAppend(Rows(0, 1, 2), Rows(3, 4));

		Assert.Equal([0L, 1, 2, 3, 4], joined!.Select(static row => row.SequenceNumber));
	}

	[Fact]
	public void NothingRead_ReturnsWhatIsHeldItself()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> held = Rows(0, 1, 2);

		Assert.Same(held, HistoryDelta.TryAppend(held, []));
	}

	[Fact]
	public void TheNumbersNeedNotStartAtZero()
		=> Assert.Equal([7L, 8, 9], HistoryDelta.TryAppend(Rows(7, 8), Rows(9))!.Select(static row => row.SequenceNumber));

	[Theory]
	[InlineData(4)]
	[InlineData(5)]
	public void AGapAfterWhatIsHeld_IsRefused(int firstRead)
		=> Assert.Null(HistoryDelta.TryAppend(Rows(0, 1, 2), Rows(firstRead)));

	[Theory]
	[InlineData(2)]
	[InlineData(0)]
	public void ARepeatOfWhatIsHeld_IsRefused(int firstRead)
		=> Assert.Null(HistoryDelta.TryAppend(Rows(0, 1, 2), Rows(firstRead, firstRead + 1)));

	[Fact]
	public void AGapInTheMiddleOfWhatWasRead_IsRefused()
		=> Assert.Null(HistoryDelta.TryAppend(Rows(0, 1, 2), Rows(3, 4, 6)));

	[Fact]
	public void EventsOutOfOrder_AreRefused()
		=> Assert.Null(HistoryDelta.TryAppend(Rows(0, 1, 2), Rows(4, 3)));

	[Fact]
	public void NothingHeld_IsNotAJoin()
		=> Assert.Throws<ArgumentOutOfRangeException>(() => HistoryDelta.TryAppend([], Rows(0)));

	private static WorkflowHistoryEventResponse[] Rows(params long[] sequenceNumbers)
		=> [.. sequenceNumbers.Select(static number => new WorkflowHistoryEventResponse { SequenceNumber = number, EventType = "TurnStarted", EventId = -1, Timestamp = DateTimeOffset.UnixEpoch })];
}
