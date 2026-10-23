// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>A guard that learns how an attempt ended after it has given control back, which is the path that waits for the guard under the shared deadline.</content>
public sealed partial class ConnectionGuardTests
{
	/// <summary>
	/// Verifies that a guard that gives control back before it learns how the attempt ended is still told when the connection fails, and that the failure then reaches the caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatLearnsAfterAYield_WhenTheConnectFails_IsToldTheFailureBeforeItReachesTheCaller()
	{
		// Arrange
		RecordingGuard guard = new() { OnObserve = async (_, _) => await Task.Yield() };
		using ClientRig rig = new(connectionGuards: [guard]);
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 1);

		// Act
		_ = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(ConnectionAttemptResult.Failed, Assert.Single(guard.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that a guard that gives control back before it learns how the attempt ended is told that the attempt was cancelled when a later guard is cancelled while it is asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatLearnsAfterAYield_WhenALaterGuardIsCancelledWhileAsked_IsToldItWasCancelled()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGuard first = new("first") { OnObserve = async (_, _) => await Task.Yield() };
		RecordingGuard second = new("second")
		{
			OnEvaluate = async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return ConnectionGuardDecision.Allow();
			},
		};
		using ClientRig rig = new(connectionGuards: [first, second]);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: cancel.Token));

		// Assert
		Assert.Equal(ConnectionAttemptResult.Cancelled, Assert.Single(first.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that a guard that gives control back and then fails while it learns how the attempt ended is logged by the type of the exception, without its message, and does not affect the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatFailsWhileLearningAfterAYield_IsLoggedByTheTypeOfTheException_AndTheCallIsNotAffected()
	{
		// Arrange
		CapturingLogger logger = new();
		RecordingGuard guard = new()
		{
			OnObserve = async (_, _) =>
			{
				await Task.Yield();
				throw new InvalidOperationException("a late failure that quotes the host");
			},
		};
		using ClientRig rig = new(logger: logger, connectionGuards: [guard]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains("ExceptionType=InvalidOperationException", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("a late failure that quotes the host", logger.AllText, StringComparison.Ordinal);
	}
}
