// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Concurrency;

/// <summary>
/// Tests for the deadline of a <see cref="TaskScope"/>. The clock moves only when a test moves it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TaskScopeDeadlineTests
{
	private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _clock = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private TaskScopeOptions Options => new() { Deadline = _deadline, TimeProvider = _clock };

	[Fact]
	public async Task RunAsync_DeadlinePasses_CancelsTheTasksAndThrowsTimeout()
	{
		Task? child = null;

		Task run = TaskScope.RunAsync(
			scope =>
			{
				child = scope.Start(cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
				return Task.CompletedTask;
			},
			Options,
			Token);

		_clock.Advance(_deadline - TimeSpan.FromMilliseconds(1));
		Assert.False(run.IsCompleted);
		_clock.Advance(TimeSpan.FromMilliseconds(1));

		await Assert.ThrowsAsync<TimeoutException>(() => run);
		Assert.True(child!.IsCanceled);
	}

	[Fact]
	public async Task RunAsync_TaskIgnoresTheDeadline_DelaysTheTimeoutUntilItEnds()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken scopeToken = default;

		Task<int> run = TaskScope.RunAsync(
			scope =>
			{
				scopeToken = scope.CancellationToken;
				_ = scope.Start(_ => release.Task);
				return Task.FromResult(1);
			},
			Options,
			Token);

		_clock.Advance(_deadline);
		Assert.True(scopeToken.IsCancellationRequested);
		Assert.False(run.IsCompleted);
		release.SetResult();

		await Assert.ThrowsAsync<TimeoutException>(() => run);
	}

	[Fact]
	public async Task RunAsync_EndsBeforeTheDeadline_ReturnsTheResult()
	{
		int result = await TaskScope.RunAsync(_ => Task.FromResult(7), Options, Token).ConfigureAwait(true);

		_clock.Advance(_deadline);
		Assert.Equal(7, result);
	}

	[Fact]
	public async Task RunAsync_FailureAndThenTheDeadline_ThrowsTheFailure()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

		Task run = TaskScope.RunAsync(
			scope =>
			{
				_ = scope.Start(_ => release.Task);
				_ = scope.Start(_ => throw new InvalidOperationException("boom"));
				return Task.CompletedTask;
			},
			Options,
			Token);

		_clock.Advance(_deadline);
		release.SetResult();

		await Assert.ThrowsAsync<InvalidOperationException>(() => run);
	}

	[Fact]
	public async Task RunAsync_CallerCancelsBeforeTheDeadline_ThrowsWithTheCallersToken()
	{
		using CancellationTokenSource caller = new();

		Task run = TaskScope.RunAsync(
			scope => scope.Start(cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken)),
			Options,
			caller.Token);

		await caller.CancelAsync();
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

		Assert.Equal(caller.Token, exception.CancellationToken);
	}

	[Fact]
	public async Task RunAsync_DeadlineOfZero_DoesNotRunTheBody()
	{
		bool ran = false;

		await Assert.ThrowsAsync<TimeoutException>(() => TaskScope.RunAsync(
			_ =>
			{
				ran = true;
				return Task.CompletedTask;
			},
			new TaskScopeOptions { Deadline = TimeSpan.Zero, TimeProvider = _clock },
			Token));

		Assert.False(ran);
	}

	[Fact]
	public async Task RunAsync_NegativeDeadline_Throws() =>
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => TaskScope.RunAsync(
			_ => Task.CompletedTask,
			new TaskScopeOptions { Deadline = TimeSpan.FromSeconds(-1), TimeProvider = _clock },
			Token));

	[Fact]
	public async Task RunAsync_NoOptions_Throws()
	{
		await Assert.ThrowsAsync<ArgumentNullException>(() => TaskScope.RunAsync(_ => Task.CompletedTask, (TaskScopeOptions)null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(() => TaskScope.RunAsync(_ => Task.FromResult(1), (TaskScopeOptions)null!, Token));
	}
}
