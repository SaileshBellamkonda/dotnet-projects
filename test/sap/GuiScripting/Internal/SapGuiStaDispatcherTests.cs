// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiStaDispatcher"/>: the apartment of the thread, ordering, cancellation, exception propagation, and disposal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiStaDispatcherTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static SapGuiStaDispatcher NewDispatcher() => new(NullLogger.Instance);

	/// <summary>
	/// Verifies that work runs on a named background STA thread of its own that is not a thread-pool thread.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_RunsOnADedicatedBackgroundStaThread()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		int callerThread = Environment.CurrentManagedThreadId;

		// Act
		(ApartmentState apartment, bool background, bool pooled, string? name, int thread) = await dispatcher
			.InvokeAsync(static () => (Thread.CurrentThread.GetApartmentState(), Thread.CurrentThread.IsBackground, Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Name, Environment.CurrentManagedThreadId), Ct)
			.WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal(ApartmentState.STA, apartment);
		Assert.True(background);
		Assert.False(pooled);
		Assert.Equal("GoldBull.Sap.GuiScripting.Sta", name);
		Assert.NotEqual(callerThread, thread);
	}

	/// <summary>
	/// Verifies that the ambient values of the caller, which carry the current trace, are visible on the thread.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_FlowsTheExecutionContextOfTheCaller()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		AsyncLocal<string> ambient = new() { Value = "first" };

		// Act
		string? first = await dispatcher.InvokeAsync(() => ambient.Value, Ct).WaitAsync(_timeout, Ct);
		ambient.Value = "second";
		string? second = await dispatcher.InvokeAsync(() => ambient.Value, Ct).WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal("first", first);
		Assert.Equal("second", second);
	}

	/// <summary>
	/// Verifies that every item runs on the same thread and that the items run in submission order.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_RunsEveryItemOnTheSameThreadInSubmissionOrder()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		List<int> order = [];
		List<int> threads = [];
		List<Task> tasks = [];

		// Act
		for (int item = 0; item < 50; item++)
		{
			int captured = item;
			tasks.Add(dispatcher.InvokeAsync(
				() =>
				{
					order.Add(captured);
					threads.Add(Environment.CurrentManagedThreadId);
				},
				Ct));
		}

		await Task.WhenAll(tasks).WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal(Enumerable.Range(0, 50), order);
		Assert.Single(threads.Distinct());
	}

	/// <summary>
	/// Verifies that the result of a function is returned and that an action completes.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_ReturnsTheResultAndCompletesActions()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		bool ran = false;

		// Act
		int result = await dispatcher.InvokeAsync(static () => 42, Ct).WaitAsync(_timeout, Ct);
		await dispatcher.InvokeAsync(() => ran = true, Ct).WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal(42, result);
		Assert.True(ran);
	}

	/// <summary>
	/// Verifies that an exception of the work item reaches the caller through the task and does not stop the thread.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WorkThrows_PropagatesAndKeepsTheThreadAlive()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		Action failing = static () => throw new InvalidOperationException("boom");

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.InvokeAsync(failing, Ct));
		int after = await dispatcher.InvokeAsync(static () => 7, Ct).WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal("boom", exception.Message);
		Assert.Equal(7, after);
	}

	/// <summary>
	/// Verifies that a token that is already cancelled returns a cancelled task and runs nothing.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_TokenAlreadyCancelled_ReturnsACancelledTaskWithoutRunning()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();
		bool ran = false;

		// Act
		Task<int> task = dispatcher.InvokeAsync(
			() =>
			{
				ran = true;
				return 1;
			},
			cancellation.Token);

		// Assert
		Assert.True(task.IsCanceled);
		Assert.False(ran);
	}

	/// <summary>
	/// Verifies that an item that is cancelled while it waits in the queue never runs.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_CancelledWhileQueued_NeverRuns()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		using ManualResetEventSlim entered = new(false);
		using ManualResetEventSlim release = new(false);
		using CancellationTokenSource cancellation = new();
		bool ran = false;
		Task blocker = dispatcher.InvokeAsync(
			() =>
			{
				entered.Set();
				release.Wait();
			},
			Ct);
		entered.Wait(Ct);
		Task<int> queued = dispatcher.InvokeAsync(
			() =>
			{
				ran = true;
				return 1;
			},
			cancellation.Token);

		// Act
		await cancellation.CancelAsync();
		release.Set();
		await blocker.WaitAsync(_timeout, Ct);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(_timeout, Ct));
		Assert.False(ran);
	}

	/// <summary>
	/// Verifies that cancelling an item that waits behind a busy thread completes its task at once, not when the thread reaches it.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_CancelledWhileTheThreadIsBusy_CompletesBeforeTheThreadIsFree()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		using ManualResetEventSlim entered = new(false);
		using ManualResetEventSlim release = new(false);
		using CancellationTokenSource cancellation = new();
		Task blocker = dispatcher.InvokeAsync(
			() =>
			{
				entered.Set();
				release.Wait();
			},
			Ct);
		entered.Wait(Ct);
		Task<int> queued = dispatcher.InvokeAsync(static () => 1, cancellation.Token);

		try
		{
			// Act
			await cancellation.CancelAsync();

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(_timeout, Ct));
			Assert.False(blocker.IsCompleted);
		}
		finally
		{
			release.Set();
			await blocker.WaitAsync(_timeout, Ct);
		}
	}

	/// <summary>
	/// Verifies that a cancellation after the delegate has started leaves the task pending and that the task ends with what the delegate did: a caller is never told that an
	/// action was canceled when it still happens.
	/// </summary>
	/// <param name="fails">Whether the delegate ends with an exception.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task InvokeAsync_CancelledWhileRunning_EndsWithTheOutcomeOfTheDelegate(bool fails)
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		using ManualResetEventSlim entered = new(false);
		using ManualResetEventSlim release = new(false);
		using CancellationTokenSource cancellation = new();
		Task<int> running = dispatcher.InvokeAsync(
			() =>
			{
				entered.Set();
				release.Wait();
				return fails ? throw new InvalidOperationException("boom") : 1;
			},
			cancellation.Token);
		entered.Wait(Ct);

		try
		{
			// Act
			await cancellation.CancelAsync();

			// Assert
			Assert.False(running.IsCompleted);
		}
		finally
		{
			release.Set();
		}

		if (fails)
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => running.WaitAsync(_timeout, Ct));
		}
		else
		{
			Assert.Equal(1, await running.WaitAsync(_timeout, Ct));
		}
	}

	/// <summary>
	/// Verifies that disposal lets the queued items finish, that later submissions are refused, and that disposing again is harmless.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DrainsQueuedItemsThenRefusesNewOnes()
	{
		// Arrange
		SapGuiStaDispatcher dispatcher = NewDispatcher();
		using ManualResetEventSlim entered = new(false);
		using ManualResetEventSlim release = new(false);
		int finished = 0;
		Task blocker = dispatcher.InvokeAsync(
			() =>
			{
				entered.Set();
				release.Wait();
				Interlocked.Increment(ref finished);
			},
			Ct);
		entered.Wait(Ct);
		Task pending = dispatcher.InvokeAsync(() => Interlocked.Increment(ref finished), Ct);

		// Act
		ValueTask disposal = dispatcher.DisposeAsync();
		release.Set();
		await disposal.AsTask().WaitAsync(_timeout, Ct);
		await Task.WhenAll(blocker, pending).WaitAsync(_timeout, Ct);

		// Assert
		Assert.Equal(2, finished);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => dispatcher.InvokeAsync(static () => 1, Ct));
		await dispatcher.DisposeAsync();
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_NullWork_Throws()
	{
		// Arrange
		await using SapGuiStaDispatcher dispatcher = NewDispatcher();
		Func<int> function = null!;
		Action action = null!;

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => dispatcher.InvokeAsync(function, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => dispatcher.InvokeAsync(action, Ct));
		Assert.Throws<ArgumentNullException>(() => new SapGuiStaDispatcher(null!));
	}
}
