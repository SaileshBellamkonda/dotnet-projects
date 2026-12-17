// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigRollbackTests
{
	#region Rollback and the step deadline

	/// <summary>
	/// Verifies that a rollback cut off by the step deadline does not replace the rejection that started it: the rejection is reported with its
	/// own code and the rollback marked as not finished (a commit request does not turn it into a commit-outcome failure or a timeout), and it is
	/// raised, not returned as a result, so that the Core client sees a failure and closes the interrupted session at once instead of logging out gracefully.
	/// The push committed before it failed, so the inverse lines (and their commit) are what runs and what the deadline cuts off.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackHitsTheDeadlineAfterARejection_RaisesTheRejectionWithAFailedRollback()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		int call = 0;
		client.OnSendConfig = async (_, _, _) =>
		{
			if (++call == 1)
			{
				return new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus", Committed = true };
			}

			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] [NT:Rollback=Failed] [NT:Partial=Yes] The device rejected the configuration line 'bogus'.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("did not finish before the step timeout", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a rollback cut off by the deadline after a mid-push failure leaves the original failure in charge: its code, not a timeout or an
	/// unknown commit outcome, with the failed rollback in the token and the message. The platform is one whose candidate belongs to the session, where the inverse lines still run.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackHitsTheDeadlineAfterALostPrompt_RaisesTheOriginalFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		int call = 0;
		client.OnSendConfig = async (_, _, _) =>
		{
			if (++call == 1)
			{
				throw new DevicePromptNotFoundException("prompt missing");
			}

			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "cisco_xr");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:PromptNotFound] [NT:Rollback=Failed] [NT:Partial=Yes] prompt missing", failure.Message, StringComparison.Ordinal);
		Assert.Contains("did not finish before the step timeout", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	#endregion

	#region The step deadline while the lines are sent

	/// <summary>
	/// Verifies that a push cut off by the step deadline while its lines are being sent says whether the device may hold part of the change: the timeout
	/// carries the partial token when the session had written a line, and none when it had not. A push that commits is an unknown commit outcome only when every
	/// line had been written (the commit is written after the last line, so the deadline may have cut it off); with a line still to be written no commit can have been
	/// sent, so it is a plain timeout, which the workflow ends as failed (and flagged) instead of reading the device back for a commit that never happened.
	/// The rollback commands are not run past the deadline, and the session is told, so the client closes the interrupted connection at once.
	/// </summary>
	/// <param name="linesSent">How many lines the session had written when the deadline elapsed (the request has two).</param>
	/// <param name="commit">Whether a commit was requested (a commit-model device type).</param>
	/// <param name="expectedCode">The expected code.</param>
	/// <param name="expectedPartial">Whether the reason carries the partial token.</param>
	[Theory]
	[InlineData(2, false, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(1, false, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(0, false, DeviceErrorCodes.TIMEOUT, false)]
	[InlineData(2, true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, true)]
	[InlineData(1, true, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(0, true, DeviceErrorCodes.TIMEOUT, false)]
	public async Task SendConfigV2Async_DeadlineHitsWhileTheLinesAreSent_SaysWhetherTheDeviceMayHoldPartOfTheChange(int linesSent, bool commit, string expectedCode, bool expectedPartial)
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			LinesSentFor = (_, _) => linesSent,
		};
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: commit ? "juniper_junos" : "cisco_ios");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = commit ? DeviceConfigOptions.CommitAfter : DeviceConfigOptions.None,
		}, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedPartial, NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(expectedPartial, failure.Message.Contains("[NT:Partial=Yes]", StringComparison.Ordinal));
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.Equal(expectedPartial ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.StartsWith(expectedPartial ? $"[NT:{expectedCode}] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00" : $"[NT:{expectedCode}] The step exceeded its timeout of 00:05:00", failure.Message, StringComparison.Ordinal);
		Assert.Equal(expectedPartial && !commit, failure.Message.Contains("the device may hold part of the change", StringComparison.Ordinal));
		Assert.Equal(expectedPartial && commit && expectedCode == DeviceErrorCodes.TIMEOUT, failure.Message.Contains("no commit had been sent", StringComparison.Ordinal));
		Assert.Equal(expectedCode == DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, NetTillerFailure.IsNonRetriable(failure));
		Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a push cut off by the deadline after it wrote lines does not run the requested rollback commands (a rollback past the deadline would be
	/// cancelled at once), says so, and reports the partial change, so that the workflow reads the device before it sends anything again.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsAfterLinesWereWrittenWithRollbackCommands_DoesNotRunThemAndSaysSo()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("may hold part of the change", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The rollback commands were not run, because the step timeout had elapsed.", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that the timeout the step raises from around the send is reported once in the failure log, at Warning, like the timeout the executor
	/// raises for every other operation, and that the message is scrubbed as such.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsWhileTheLinesAreSent_LogsOneWarningLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, logger, time);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		_ = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={DeviceErrorCodes.TIMEOUT}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a push that commits, cut off by the deadline while the guard's check runs, is a plain timeout and not an unknown commit outcome: no line was
	/// written, so no commit was sent, and the workflow must not read the device back as if one were in flight. Nothing was accepted, so it is not flagged.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsInTheGuardCheckOfAPushThatCommits_IsAPlainTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendCommand = async (_, command, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastCommandToken).ConfigureAwait(true);
			return new CommandResult { Command = command, Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			Guard = new DeviceConfigGuardV2("show configuration", SkipIfMatches: "marker"),
		}, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
		Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a push that commits, cut off by the deadline before a session is open (waiting for the device's slot, connecting), is a plain timeout too:
	/// nothing was sent to the device, so no commit can have been. It is the timeout the executor reports for any operation that sent nothing.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsBeforeTheSessionIsOpenOfAPushThatCommits_IsAPlainTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		NetTillerStepExecutor executor = new(
			TestHarness.StepOptions(),
			TestHarness.CoreOptions(o => o.DeviceType = "juniper_junos"),
			telemetry: null,
			timeProvider: time,
			logger: null,
			registry: AllDrivers.Registry);
		NetTillerConfigSteps steps = new(client, new NeverOpensRunner(), executor);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:05:00.", failure.Message);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that the same cut-off with every line written, where the deadline may have cut the last reply or the commit itself, stays an unknown commit outcome
	/// with the partial token: the workflow must read the device back, and the flag says the change may be there.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsAfterEveryLineOfAPushThatCommits_IsAnUnknownCommitOutcome()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00 while a commit was requested", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies the message of a push that commits and is cut off with a line still to be written: it says that nothing was committed, that the lines may still be
	/// in the candidate configuration, and that the rollback commands were not run.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsBeforeTheLastLineOfAPushThatCommits_SaysNothingWasCommittedAndTheCandidateMayHoldLines()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new() { LinesSentFor = static (_, _) => 1 };
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("no commit had been sent, so the change is not in effect", failure.Message, StringComparison.Ordinal);
		Assert.Contains("candidate configuration", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The rollback commands were not run", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("while a commit was requested", failure.Message, StringComparison.Ordinal);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// A runner whose session never opens (the device's concurrency slot is never granted, or the connection never completes): it waits for the step deadline.
	/// </summary>
	private sealed class NeverOpensRunner : IDeviceRunner
	{
		public async Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			throw new InvalidOperationException("The session never opens.");
		}
	}

	#endregion
}
