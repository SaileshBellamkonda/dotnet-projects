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
	private const string HISTORY = """
		[
			{"eventType":"ExecutionStarted","name":"NetTiller/Config/Push","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Config/Send","eventId":0},
			{"eventType":"TaskCompleted","taskScheduledId":0,"result":"{\"applied\":true}","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Command/SendBatch","eventId":1},
			{"eventType":"TaskCompleted","taskScheduledId":1,"result":"{\"mismatch\":true}","eventId":-1},
			{"eventType":"TimerCreated","eventId":2},
			{"eventType":"TaskScheduled","name":"lab/NetTiller/Command/SendBatch","eventId":3},
			{"eventType":"TaskFailed","taskScheduledId":3,"reason":"[NT:ConnectFailed] Failed to connect to '127.0.0.1:1' (ConnectionReset).","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Command/SendBatch","eventId":4},
			{"eventType":"TaskFailed","taskScheduledId":4,"reason":"[NT:Timeout] The read timed out.","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Config/Send","eventId":5},
			{"eventType":"TaskFailed","taskScheduledId":5,"reason":"[NT:ConnectFailed] The SSH connection failed (ConnectionLost).","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Command/SendBatch","eventId":7},
			{"eventType":"TaskFailed","taskScheduledId":7,"reason":"boom, no code","eventId":-1},
			{"eventType":"TaskScheduled","name":"NetTiller/Command/SendBatch","eventId":6},
			{"eventType":"TaskCompleted","taskScheduledId":6,"result":"{\"mismatch\":false}","eventId":-1}
		]
		""";

	/// <summary>Verifies that failed attempts are counted per operation and per code (a keyed domain's name counts like the default one), and that without a code every NetTiller failure counts but a reason without a code does not.</summary>
	[Fact]
	public void FailedAttempts_CountsThePerOperationFailuresOfACode()
	{
		// Arrange
		ClabHistory history = ClabHistory.Parse(HISTORY);

		// Act / Assert
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.TIMEOUT));
		Assert.Equal(2, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_ACTIVITY));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY));
		Assert.Equal(0, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONNECTION_TEST_ACTIVITY));
	}

	/// <summary>Verifies that the results of the completed activities of an operation come back in completion order, and that a failed or unfinished attempt has none.</summary>
	[Fact]
	public void CompletedResults_ListsTheResultsOfTheCompletedActivitiesInOrder()
	{
		// Arrange
		ClabHistory history = ClabHistory.Parse(HISTORY);

		// Act
		IReadOnlyList<string> batches = SshdRestartHistory.CompletedResults(history, SshdRestartHistory.SEND_BATCH_ACTIVITY);

		// Assert
		Assert.Equal(["{\"mismatch\":true}", "{\"mismatch\":false}"], batches);
		Assert.Equal(["{\"applied\":true}"], SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY));
		Assert.Empty(SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONNECTION_TEST_ACTIVITY));
	}

	/// <summary>Verifies that the completions after the last failure are counted: the one that follows the refusals counts, the one before them does not, and with no failure every completion counts.</summary>
	[Fact]
	public void CompletedAfterLastFailure_CountsOnlyTheCompletionsThatFollowTheLastFailure()
	{
		// Arrange
		ClabHistory history = ClabHistory.Parse(HISTORY);

		// Act / Assert
		Assert.Equal(1, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.SEND_BATCH_ACTIVITY));
		Assert.Equal(0, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY));
		Assert.Equal(0, SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.CONNECTION_TEST_ACTIVITY));
		Assert.Equal(2, SshdRestartHistory.CompletedAfterLastFailure(ClabHistory.Parse(HISTORY.Replace("\"TaskFailed\"", "\"TimerFired\"", StringComparison.Ordinal)), SshdRestartHistory.SEND_BATCH_ACTIVITY));
	}

	/// <summary>Verifies that the helpers reject a missing history and a blank operation.</summary>
	[Fact]
	public void Helpers_RejectNullAndBlankArguments()
	{
		// Arrange
		ClabHistory history = ClabHistory.Parse("[]");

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
