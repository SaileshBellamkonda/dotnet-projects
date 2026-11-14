// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Hermetic tests (no Docker) of <see cref="SshdRestartHistory"/> and of the argument checks of <see cref="SshdRestartLab"/>: the live tests wait on, and assert, what these helpers read, so a wrong count must not hide in a
/// test that never runs on a machine without Docker. The sample is the shape of a real run, a verification that is refused twice with the retriable connect code and passes the third time.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshdRestartHistoryTests
{
	/// <summary>The shape of a real run: a verification refused twice (one failure with the retriable connect code, one with the timeout code), a configuration send that failed, an attempt that failed with no code, and the pass.</summary>
	/// <param name="failuresAsTimers"><see langword="true"/> to play every failure as a fired timer instead, which leaves a history without a failed step.</param>
	/// <returns>The history.</returns>
	private static WorkflowHistory Sample(bool failuresAsTimers = false)
	{
		DateTime at = new(2026, 10, 10, 0, 0, 0, DateTimeKind.Utc);
		WorkflowEvent Scheduled(int id, string name) => new StepScheduledRecord { EventId = id, Name = name };
		WorkflowEvent Completed(int scheduledId, string result) => new StepCompletedRecord { EventId = -1, TaskScheduledId = scheduledId, Result = result };
		WorkflowEvent Failed(int scheduledId, string reason) => failuresAsTimers
			? new TimerFiredRecord { EventId = -1, TimerId = scheduledId, FireAt = at }
			: new StepFailedRecord { EventId = -1, TaskScheduledId = scheduledId, Reason = reason };

		return WorkflowHistory.FromEvents(
		[
			Scheduled(0, "NetTiller/Config/Send"),
			Completed(0, "{\"applied\":true}"),
			Scheduled(1, "NetTiller/Command/SendBatch"),
			Completed(1, "{\"mismatch\":true}"),
			new TimerCreatedRecord { EventId = 2, FireAt = at },
			Scheduled(3, "lab/NetTiller/Command/SendBatch"),
			Failed(3, "[NT:ConnectFailed] Failed to connect to '127.0.0.1:1' (ConnectionReset)."),
			Scheduled(4, "NetTiller/Command/SendBatch"),
			Failed(4, "[NT:Timeout] The read timed out."),
			Scheduled(5, "NetTiller/Config/Send"),
			Failed(5, "[NT:ConnectFailed] The SSH connection failed (ConnectionLost)."),
			Scheduled(7, "NetTiller/Command/SendBatch"),
			Failed(7, "boom, no code"),
			Scheduled(6, "NetTiller/Command/SendBatch"),
			Completed(6, "{\"mismatch\":false}"),
		]);
	}

	/// <summary>Verifies that failed attempts are counted per operation and per code (a keyed domain's name counts like the default one), and that without a code every NetTiller failure counts but a reason without a code does not.</summary>
	[Fact]
	public void FailedAttempts_CountsThePerOperationFailuresOfACode()
	{
		// Arrange
		WorkflowHistory history = Sample();

		// Act / Assert
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_STEP, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_STEP, DeviceErrorCodes.TIMEOUT));
		Assert.Equal(2, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_STEP));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_STEP, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_STEP));
		Assert.Equal(0, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONNECTION_TEST_STEP));
	}

	/// <summary>Verifies that the results of the completed steps of an operation come back in completion order, and that a failed or unfinished attempt has none.</summary>
	[Fact]
	public void CompletedResults_ListsTheResultsOfTheCompletedStepsInOrder()
	{
		// Arrange
		WorkflowHistory history = Sample();

		// Act
		IReadOnlyList<string> batches = SshdRestartHistory.CompletedResults(history, SshdRestartHistory.SEND_BATCH_STEP);

		// Assert
		Assert.Equal(["{\"mismatch\":true}", "{\"mismatch\":false}"], batches);
		Assert.Equal(["{\"applied\":true}"], SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONFIG_SEND_STEP));
		Assert.Empty(SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONNECTION_TEST_STEP));
	}

	/// <summary>Verifies that the completions after the last failure are counted: the one that follows the refusals counts, the one before them does not, and with no failure every completion counts.</summary>
	[Fact]
	public void CompletedAfterLastFailure_CountsOnlyTheCompletionsThatFollowTheLastFailure()
	{
		// Arrange
		WorkflowHistory history = Sample();

		// Act / Assert
		Assert.Equal(1, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.SEND_BATCH_STEP));
		Assert.Equal(0, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.CONFIG_SEND_STEP));
		Assert.Equal(0, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.CONNECTION_TEST_STEP));
		Assert.Equal(2, SshdRestartHistory.CompletedAfterLastFailure(Sample(failuresAsTimers: true), SshdRestartHistory.SEND_BATCH_STEP));
	}

	/// <summary>Verifies that the helpers reject a missing history and a blank operation.</summary>
	[Fact]
	public void Helpers_RejectNullAndBlankArguments()
	{
		// Arrange
		WorkflowHistory history = WorkflowHistory.FromEvents([]);

		// Act / Assert
		_ = Assert.Throws<ArgumentNullException>(() => SshdRestartHistory.FailedAttempts(null!, "op"));
		_ = Assert.Throws<ArgumentException>(() => SshdRestartHistory.FailedAttempts(history, " "));
		_ = Assert.Throws<ArgumentNullException>(() => SshdRestartHistory.CompletedResults(null!, "op"));
		_ = Assert.Throws<ArgumentException>(() => SshdRestartHistory.CompletedResults(history, string.Empty));
		_ = Assert.Throws<ArgumentNullException>(() => SshdRestartHistory.CompletedAfterLastFailure(null!, "op"));
		_ = Assert.Throws<ArgumentException>(() => SshdRestartHistory.CompletedAfterLastFailure(history, " "));
	}

	/// <summary>Verifies the fleet order the live tests rely on: a healthy canary first, the node that goes away second, a healthy node last, four distinct nodes in the lab with the single-device node among them.</summary>
	[Fact]
	public void TheLab_OrdersTheFleetAsCanaryDownNodeAndLastNode()
	{
		// Act
		string[] all = [SshdRestartLab.SINGLE_NODE, .. SshdRestartLab.FleetNodes];

		// Assert
		Assert.Equal(3, SshdRestartLab.FleetNodes.Count);
		Assert.Equal(4, all.Distinct(StringComparer.Ordinal).Count());
		Assert.DoesNotContain(SshdRestartLab.SINGLE_NODE, SshdRestartLab.FleetNodes);
		Assert.Equal("/run/service/svc-openssh-server", SshdRestartLab.SSHD_SERVICE);
	}
}
