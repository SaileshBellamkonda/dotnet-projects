// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class DeviceStepRunnerTests
{
	#region Deadline

	/// <summary>
	/// Verifies that the deadline of the run is the timeout of the options and that the step timeout of the credential domain is the deadline when the run names none: the body is cancelled at the deadline and the failure is <c>Timeout</c>.
	/// </summary>
	/// <param name="runSeconds">The timeout of the run in seconds, or zero for none.</param>
	/// <param name="domainSeconds">The step timeout of the credential domain in seconds.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(30, 300)]
	[InlineData(0, 10)]
	public async Task RunAsync_CutsTheBodyOffAtTheDeadline(int runSeconds, int domainSeconds)
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.StepTimeout = TimeSpan.FromSeconds(domainSeconds)), timeProvider: time));
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = runSeconds == 0 ? null : TimeSpan.FromSeconds(runSeconds) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(runSeconds == 0 ? domainSeconds : runSeconds));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a body that ignores its token is abandoned once the deadline and the time that Core needs to close a connection have passed, and that the failure is <c>Timeout</c>, so that a hung body cannot hold the step.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyIgnoresItsToken_AbandonsItAfterTheDeadlineAndTheCloseTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerOptions core = TestHarness.CoreOptions(static o => o.SessionCloseTimeout = TimeSpan.FromSeconds(5));
		DeviceStepRunner runner = Runner(TestHarness.Executor(coreOptions: core, timeProvider: time));
		TaskCompletionSource<string> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, _ => never.Task, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(30));
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(5));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a deadline that elapses during a step that may have sent a commit is reported as <c>CommitOutcomeUnknown</c> with the token for a device that may have changed.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheDeadlineElapsesDuringACommit_ReportsCommitOutcomeUnknown()
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(timeProvider: time));
		DeviceStepRunOptions options = new() { ChangesDevice = true, CommitRequested = true, Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Audit/Write", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(30));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a timeout of a run that is zero, negative or longer than 24 hours is refused.
	/// </summary>
	/// <param name="milliseconds">The timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1_000)]
	[InlineData(86_400_001)]
	public void RunAsync_RefusesATimeoutOutsideItsBounds(int milliseconds)
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		ArgumentOutOfRangeException refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options, CancellationToken.None); });

		// Assert
		Assert.Equal("options", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a timeout of 24 hours, the longest, is accepted.
	/// </summary>
	[Fact]
	public async Task RunAsync_AcceptsATimeoutOfTwentyFourHours()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromHours(24) };

		// Act
		string result = await runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options, CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal("x", result);
	}

	#endregion
}
