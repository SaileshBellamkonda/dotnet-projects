// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests that <see cref="NetTillerStepExecutor"/> limits a timeout that a caller passes to the longest time that its timers take.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepExecutorTimeoutClampTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a timeout above the limit of the platform timers runs the operation, and that the step then ends with the timeout once the longest time (<see cref="int.MaxValue"/> milliseconds) has passed.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithATimeoutAboveTheLimit_EndsAtTheLongestTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(TestHarness.StepOptions(), timeProvider: time);

		// Act
		Task<int> running = executor.RunAsync<int>(
			NetTillerOperations.COMMAND_SEND,
			null,
			async token =>
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
				return 0;
			},
			CancellationToken.None,
			timeout: TimeSpan.FromDays(365));
		bool endedAtOnce = running.IsCompleted;
		time.Advance(TimeSpan.FromMilliseconds(int.MaxValue));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.False(endedAtOnce);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}
}
