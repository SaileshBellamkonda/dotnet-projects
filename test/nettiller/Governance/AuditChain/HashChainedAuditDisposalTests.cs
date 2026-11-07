// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the disposal of the sink, which the container calls when it is disposed: it waits for the record that is being written, but only for the bound that the sink puts on itself (counted by the time provider of the container, here a fake clock that the test
/// moves), after which it leaves the destination alone and says so in the status; the calls that wait behind the record are dropped and counted; and the container makes the sink wait with its own time provider.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it; the tests dispose the sink.")]
public sealed class HashChainedAuditDisposalTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(5);

	private static readonly AuditEvent _started = Baseline with { Outcome = AuditOutcome.Started };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Starts a disposal and returns once it waits for the chain, or has ended. The asynchronous disposal has armed its bound on the clock when it returns its task. The synchronous one blocks its caller, so it runs on a thread of
	// its own, which can be seen to wait.
	private static async Task<Task> StartDisposalAsync(HashChainedAuditSink sink, bool asynchronous, ManualTimeProvider time)
	{
		if (asynchronous)
		{
			Task started = sink.DisposeAsync().AsTask();
			Assert.Equal(1, time.LiveTimerCount);
			return started;
		}

		TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Thread disposer = new(() => Dispose(sink, done)) { IsBackground = true };
		disposer.Start();

		// A short block, on a lock that another thread holds, shows the same state as the wait for the chain: only a thread that is still blocked a moment later counts.
		bool waiting = false;
		while (!waiting && !done.Task.IsCompleted)
		{
			await UntilAsync(() => done.Task.IsCompleted || IsBlocked(disposer));
			await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
			waiting = IsBlocked(disposer);
		}

		return done.Task;
	}

	private static bool IsBlocked(Thread thread) => (thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0;

	// A failure of the disposal on a thread of its own would end the test process, so it is carried to the task that the test awaits.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure is carried to the awaiting test, which fails with it.")]
	private static void Dispose(HashChainedAuditSink sink, TaskCompletionSource done)
	{
		try
		{
			sink.Dispose();
			_ = done.TrySetResult();
		}
		catch (Exception ex)
		{
			_ = done.TrySetException(ex);
		}
	}

	/// <summary>
	/// Verifies that a disposal gives up when the write that holds the chain does not finish: it waits the whole bound (five seconds of the time provider, not a moment less), then returns without disposing the destination, which a write may still be using, and counts the
	/// destination as abandoned in the status. The write that was held still finishes when the destination lets go, and the sink was not faulted by the disposal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhenTheWriteThatHoldsTheChainDoesNotFinish_GivesUpAtTheBoundAndLeavesTheDestinationAlone()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task disposal = sink.DisposeAsync().AsTask();
		Assert.Equal(1, time.LiveTimerCount);

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));
		bool doneBeforeTheBound = disposal.IsCompleted;
		time.Advance(TimeSpan.FromTicks(1));
		await disposal.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		long abandoned = sink.AbandonedStreams;
		int disposedAtTheBound = destination.Disposals;
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.False(doneBeforeTheBound);
		Assert.Equal(1, abandoned);
		Assert.Equal(0, disposedAtTheBound);
		Assert.Equal(0, destination.Disposals);
		Assert.Single(Lines(destination));
		Assert.False(sink.IsFaulted);
		Assert.Equal(0, sink.DroppedRecords);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies the edge of the bound from the inside: a write that finishes when the clock stands one tick before the bound is waited for, so the disposal does not give up, and the destination is disposed and nothing is counted as abandoned. A bound that is shorter,
	/// even by a tick, would have given up before the write finished.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhenTheWriteFinishesOneTickBeforeTheBound_WaitsForItAndDisposesTheDestination()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task disposal = sink.DisposeAsync().AsTask();
		Assert.Equal(1, time.LiveTimerCount);

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));

		// The timer of the bound is released inside Advance when it fires: while it is armed, the disposal has not given up.
		bool boundFiredEarly = time.LiveTimerCount == 0;
		bool gaveUpEarly = disposal.IsCompleted;
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await disposal.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.False(boundFiredEarly);
		Assert.False(gaveUpEarly);
		Assert.Equal(1, destination.Disposals);
		Assert.Equal(0, sink.AbandonedStreams);
		Assert.Single(Lines(destination));
	}

	/// <summary>
	/// Verifies that the synchronous disposal does not depend on the clock of the sink to stop waiting: it blocks the calling thread, so its bound is counted in real time. A clock that never ticks (the manual clock of the tests, or any provider whose timers
	/// do not fire) must not leave a disposal that races a stuck write blocked for ever. The disposal gives up after the real bound, leaves the destination alone and counts it as abandoned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_WhenTheWriteThatHoldsTheChainDoesNotFinishAndTheClockNeverTicks_GivesUpAfterTheBoundInRealTime()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		await Task.Run(sink.Dispose, Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
		long abandoned = sink.AbandonedStreams;
		int disposedAtTheBound = destination.Disposals;
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(1, abandoned);
		Assert.Equal(0, disposedAtTheBound);
		Assert.Equal(0, destination.Disposals);
		Assert.Equal(0, time.LiveTimerCount);
		Assert.False(sink.IsFaulted);
	}

	/// <summary>
	/// Verifies that only the first disposal does anything, in either way: after a disposal that gave up, another disposal returns at once without waiting for the bound again and without counting the destination a second time, which is what a container that disposes
	/// the one instance through the three services it is registered as needs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_CalledAgainAfterTheDisposalGaveUp_ReturnsAtOnceAndCountsNothingMore()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task first = sink.DisposeAsync().AsTask();
		time.Advance(_bound);
		await first.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		await Task.Run(sink.Dispose, Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await sink.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), Ct);
		int timersAfterwards = time.LiveTimerCount;
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(1, sink.AbandonedStreams);
		Assert.Equal(0, timersAfterwards);
		Assert.Equal(0, destination.Disposals);
	}

	/// <summary>
	/// Verifies that a disposal that does not have to wait the whole bound waits for the record that is being written and then disposes the destination, once, and counts nothing as abandoned: it is still waiting while the write is held, and done when the write is let go.
	/// </summary>
	/// <param name="asynchronous">Whether the sink is disposed with the asynchronous disposal.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_WhenTheWriteFinishesWithinTheBound_WaitsForItAndDisposesTheDestination(bool asynchronous)
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task disposal = await StartDisposalAsync(sink, asynchronous, time);

		// Act
		bool doneWhileHeld = disposal.IsCompleted;
		int disposedWhileHeld = destination.Disposals;
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await disposal.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.False(doneWhileHeld);
		Assert.Equal(0, disposedWhileHeld);
		Assert.Equal(1, destination.Disposals);
		Assert.Equal(0, sink.AbandonedStreams);
		Assert.Single(Lines(destination));
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies what a disposal does to the calls that are waiting for the chain behind the record that is being written: they are not drained but dropped and counted, the call of a start fails with an object-disposed exception and any other call returns, and only the record that
	/// was being written is in the destination, which is then disposed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WithCallsWaitingBehindTheRecordBeingWritten_DropsThemAndCountsThem()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 8, time);
		Task held = sink.WriteAsync(Baseline with { Sequence = 1 }, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task waitingStart = sink.WriteAsync(_started, Ct).AsTask();
		Task waitingOther = sink.WriteAsync(Baseline with { Sequence = 3 }, Ct).AsTask();
		await UntilAsync(() => sink.PendingRecords == 3);

		// Act
		Task disposal = sink.DisposeAsync().AsTask();
		_ = hold.TrySetResult();
		await held.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await disposal.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Exception? start = await Record.ExceptionAsync(() => waitingStart.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		Exception? other = await Record.ExceptionAsync(() => waitingOther.WaitAsync(TimeSpan.FromSeconds(30), Ct));

		// Assert
		Assert.IsType<ObjectDisposedException>(start);
		Assert.Null(other);
		Assert.Equal(2, sink.DroppedRecords);
		Assert.Equal("1", ValueOf(Assert.Single(Lines(destination)), "sequence"));
		Assert.Equal(1, destination.Disposals);
		Assert.Equal(0, sink.AbandonedStreams);
		Assert.Equal(0, sink.PendingRecords);
	}

	/// <summary>
	/// Verifies that the container makes the sink wait with its own time provider: a disposal of the container, with a write that is held, is bounded by the fake clock of the container (a timer on it is waiting, and moving it by the bound ends the disposal), the destination
	/// is left alone and the status that the host got from the container says that it was abandoned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_OfTheContainer_BoundsTheWaitWithTheTimeProviderOfTheContainer()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(() => destination));
		ServiceProvider provider = services.BuildServiceProvider();
		IAuditSink sink = provider.GetRequiredService<IAuditSink>();
		IAuditChainStatus status = provider.GetRequiredService<IAuditChainStatus>();
		Task write = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task disposal = provider.DisposeAsync().AsTask();
		Assert.Equal(1, time.LiveTimerCount);

		// Act
		time.Advance(_bound);
		await disposal.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(1, status.AbandonedStreams);
		Assert.Equal(0, destination.Disposals);
		Assert.Single(Lines(destination));
	}
}
