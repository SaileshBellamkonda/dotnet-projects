// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Concurrency;

/// <summary>
/// Tests for <see cref="TaskScope"/>. Every order of events is set by completion sources, so none depends on timing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TaskScopeTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task RunAsync_ChildrenSucceed_ReturnsAfterThemWithTheResult()
	{
		TaskCompletionSource release = CreateSignal();
		Task? child = null;

		Task<int> run = TaskScope.RunAsync(
			scope =>
			{
				child = scope.Start(_ => release.Task);
				return Task.FromResult(42);
			},
			Token);

		Assert.False(run.IsCompleted);
		release.SetResult();
		Assert.Equal(42, await run.ConfigureAwait(true));
		Assert.True(child!.IsCompletedSuccessfully);
	}

	[Fact]
	public async Task RunAsync_ChildFails_CancelsTheSiblingAndAwaitsItBeforeRethrowing()
	{
		TaskCompletionSource fail = CreateSignal();
		bool siblingEnded = false;
		Task? sibling = null;

		Task run = TaskScope.RunAsync(
			scope =>
			{
				sibling = scope.Start(async cancellationToken =>
				{
					try
					{
						await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(true);
					}
					finally
					{
						siblingEnded = true;
					}
				});
				_ = scope.Start(_ => FailAfterAsync(fail.Task, "boom"));
				return Task.CompletedTask;
			},
			Token);

		Assert.False(run.IsCompleted);
		fail.SetResult();
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => run);

		Assert.Equal("boom", exception.Message);
		Assert.Contains(nameof(FailAfterAsync), exception.StackTrace, StringComparison.Ordinal);
		Assert.True(siblingEnded);
		Assert.True(sibling!.IsCanceled);
	}

	[Fact]
	public async Task RunAsync_SiblingIgnoresCancellation_IsStillAwaited()
	{
		TaskCompletionSource release = CreateSignal();
		CancellationToken scopeToken = default;

		Task run = TaskScope.RunAsync(
			scope =>
			{
				scopeToken = scope.CancellationToken;
				_ = scope.Start(_ => release.Task);
				_ = scope.Start(_ => throw new InvalidOperationException("boom"));
				return Task.CompletedTask;
			},
			Token);

		Assert.True(scopeToken.IsCancellationRequested);
		Assert.False(run.IsCompleted);
		release.SetResult();
		await Assert.ThrowsAsync<InvalidOperationException>(() => run);
	}

	[Fact]
	public async Task RunAsync_BodyFails_CancelsTheChildrenAndRethrows()
	{
		Task? child = null;

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => TaskScope.RunAsync(
			scope =>
			{
				child = scope.Start(cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
				throw new InvalidOperationException("body");
			},
			Token));

		Assert.Equal("body", exception.Message);
		Assert.True(child!.IsCanceled);
	}

	[Fact]
	public async Task RunAsync_SeveralFailures_ThrowsAllOfThemInOrder()
	{
		AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => TaskScope.RunAsync(
			scope =>
			{
				_ = scope.Start(_ => throw new InvalidOperationException("first"));
				_ = scope.Start(_ => throw new ArgumentException("second"));
				throw new InvalidOperationException("body");
			},
			Token));

		Assert.Collection(
			exception.InnerExceptions,
			static first => Assert.Equal("first", first.Message),
			static second => Assert.IsType<ArgumentException>(second),
			static body => Assert.Equal("body", body.Message));
	}

	[Fact]
	public async Task RunAsync_BodyPassesOnTheFailureOfAChild_ThrowsItOnce() =>
		await Assert.ThrowsAsync<InvalidOperationException>(() => TaskScope.RunAsync(
			scope => scope.Start(_ => throw new InvalidOperationException("boom")),
			Token));

	[Fact]
	public async Task RunAsync_BodyCatchesTheFailureOfAChild_StillFails() =>
		await Assert.ThrowsAsync<InvalidOperationException>(() => TaskScope.RunAsync(
			async scope =>
			{
				try
				{
					await scope.Start(_ => throw new InvalidOperationException("boom")).ConfigureAwait(true);
				}
				catch (InvalidOperationException)
				{
					// The scope owns the failure; catching it here does not undo it.
				}
			},
			Token));

	[Fact]
	public async Task RunAsync_ChildCancelledByItsOwnToken_IsAFailureThatCancelsTheSiblings()
	{
		using CancellationTokenSource own = new();
		await own.CancelAsync();
		Task? sibling = null;

		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TaskScope.RunAsync(
			scope =>
			{
				sibling = scope.Start(cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
				_ = scope.Start(_ => Task.FromCanceled(own.Token));
				return Task.CompletedTask;
			},
			Token));

		Assert.Equal(own.Token, exception.CancellationToken);
		Assert.True(sibling!.IsCanceled);
	}

	[Fact]
	public async Task RunAsync_CallerCancels_CancelsTheChildrenAndThrowsWithTheCallersToken()
	{
		using CancellationTokenSource caller = new();
		Task? child = null;

		Task run = TaskScope.RunAsync(
			scope =>
			{
				child = scope.Start(cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
				return Task.CompletedTask;
			},
			caller.Token);

		await caller.CancelAsync();
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

		Assert.Equal(caller.Token, exception.CancellationToken);
		Assert.True(child!.IsCanceled);
	}

	[Fact]
	public async Task RunAsync_TokenAlreadyCancelled_DoesNotRunTheBody()
	{
		using CancellationTokenSource caller = new();
		await caller.CancelAsync();
		bool ran = false;

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TaskScope.RunAsync(
			_ =>
			{
				ran = true;
				return Task.CompletedTask;
			},
			caller.Token));

		Assert.False(ran);
	}

	[Fact]
	public async Task Start_FromAChildAfterTheBodyReturned_IsAwaited()
	{
		TaskCompletionSource releaseFirst = CreateSignal();
		TaskCompletionSource secondStarted = CreateSignal();
		TaskCompletionSource releaseSecond = CreateSignal();

		Task run = TaskScope.RunAsync(
			scope =>
			{
				_ = scope.Start(async cancellationToken =>
				{
					await releaseFirst.Task.ConfigureAwait(true);
					_ = scope.Start(_ => releaseSecond.Task);
					secondStarted.SetResult();
				});
				return Task.CompletedTask;
			},
			Token);

		releaseFirst.SetResult();
		await secondStarted.Task.WaitAsync(Token);
		Assert.False(run.IsCompleted);
		releaseSecond.SetResult();
		await run.ConfigureAwait(true);
	}

	[Fact]
	public async Task Start_AfterTheScopeEnded_Throws()
	{
		TaskScope? escaped = null;

		await TaskScope.RunAsync(
			scope =>
			{
				escaped = scope;
				return Task.CompletedTask;
			},
			Token);

		Assert.Throws<InvalidOperationException>(() => { _ = escaped!.Start(_ => Task.CompletedTask); });
	}

	[Fact]
	public async Task Arguments_Null_Throw()
	{
		await Assert.ThrowsAsync<ArgumentNullException>(() => TaskScope.RunAsync(null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(() => TaskScope.RunAsync<int>(null!, Token));
		await TaskScope.RunAsync(
			scope =>
			{
				Assert.Throws<ArgumentNullException>(() => { _ = scope.Start(null!); });
				return Task.CompletedTask;
			},
			Token);
	}

	private static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private static async Task FailAfterAsync(Task signal, string message)
	{
		await signal.ConfigureAwait(true);
		throw new InvalidOperationException(message);
	}
}
