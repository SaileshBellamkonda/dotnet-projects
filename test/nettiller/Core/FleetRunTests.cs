// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the corners of <see cref="FleetRun{T}"/> that a <see cref="FleetRunner"/> cannot reach on purpose: a run that is asked to abort after it released its source, one that has no source to abort, and the results a streaming run
/// keeps. A cancellation is also placed at the points where a call is between its end and the record of its result (the call ended well, the call ended badly, and the call
/// failed after its operation returned), the results of a cancelled run are read before and after its calls end, and the cancellation finds a second attempt of a call (a host filter that runs the operation again) running.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1069:Test methods with a Timeout should reference TestContext.Current.CancellationToken", Justification = "The timeout is a guard against a hang, because a hung test would hold the shared test lock.")]
public sealed class FleetRunTests
{
	private static Task<int> ReturnOne(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) => Task.FromResult(1);

	// The run disposes its source once every worker has ended and the run released it, so this is the point after which nothing of the run is still going.
	private static bool IsReleased(CancellationTokenSource source)
	{
		try
		{
			_ = source.Token;
			return false;
		}
		catch (ObjectDisposedException)
		{
			return true;
		}
	}

	private static Task WaitUntilReleasedAsync(CancellationTokenSource source) => FleetWait.UntilAsync(() => IsReleased(source), "every worker of the run ended and the run released its source");

	private static FleetRun<int> CreateRun(INetTillerClient client, TimeProvider time, int targets, Func<DeviceTarget, DeviceSession, CancellationToken, Task<int>> operation, CancellationTokenSource abort) =>
		new(client, time, [.. Enumerable.Range(0, targets).Select(static index => new DeviceTarget($"device-{index}.example.com"))], operation, new FleetOptions { MaxDegreeOfParallelism = Math.Max(targets, 1) }, abort.Token, stream: null, abort);

	private sealed class HookedTimeProvider : TimeProvider
	{
		private readonly ManualTimeProvider _inner = new();

		private Action? _onNextTimestamp;

		public override long TimestampFrequency => _inner.TimestampFrequency;

		public override TimeZoneInfo LocalTimeZone => _inner.LocalTimeZone;

		/// <summary>Runs <paramref name="action"/> once, on the thread that reads the clock next, after the read is taken; reading the clock from inside the action does not run it again.</summary>
		/// <param name="action">What to run.</param>
		public void RunOnNextTimestamp(Action action) => Volatile.Write(ref _onNextTimestamp, action);

		public override long GetTimestamp()
		{
			long timestamp = _inner.GetTimestamp();
			Interlocked.Exchange(ref _onNextTimestamp, null)?.Invoke();
			return timestamp;
		}

		public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => _inner.CreateTimer(callback, state, dueTime, period);
	}

	private sealed class ScriptedClient(Func<Func<DeviceSession, CancellationToken, Task<int>>, CancellationToken, Task<int>> script) : INetTillerClient
	{
		public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(target);
			ArgumentNullException.ThrowIfNull(operation);

			if (operation is not Func<DeviceSession, CancellationToken, Task<int>> typed)
			{
				throw new NotSupportedException("The scripted client runs operations that return an int.");
			}

			return (Task<T>)(object)script(typed, cancellationToken);
		}

		public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>
	/// Verifies that asking a run to abort after the run released its source does nothing: the workers are done, so there is nothing left to cancel, and the disposed source is not a failure.
	/// </summary>
	[Fact]
	public void Abort_AfterTheRunReleasedItsSource_DoesNothing()
	{
		// Arrange
		using CancellationTokenSource abort = new();
		FleetRun<int> run = new(new FleetClientDouble(), TimeProvider.System, [], ReturnOne, new FleetOptions(), abort.Token, stream: null, abort);
		run.Start();

		// Act
		Exception? failure = Record.Exception(run.Abort);

		// Assert
		Assert.Null(failure);
		Assert.True(run.IsCompleted);
	}

	/// <summary>
	/// Verifies that a run with no source of its own to cancel ignores a request to abort.
	/// </summary>
	[Fact]
	public void Abort_WithoutASource_DoesNothing()
	{
		// Arrange
		FleetRun<int> run = new(new FleetClientDouble(), TimeProvider.System, [], ReturnOne, new FleetOptions(), CancellationToken.None);
		run.Start();

		// Act
		Exception? failure = Record.Exception(run.Abort);

		// Assert
		Assert.Null(failure);
		Assert.Empty(run.Results);
	}

	/// <summary>
	/// Verifies that a run which hands its results to a stream keeps none of them: the caller of a large fleet that streams the results does not hold every value until the end, and the results of such a run are only in the stream.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Results_ForARunThatStreams_KeepsNoResult()
	{
		// Arrange
		Channel<FleetResult<int>> channel = Channel.CreateUnbounded<FleetResult<int>>();
		FleetRun<int> run = new(new FleetClientDouble(), TimeProvider.System, [new DeviceTarget("device-0.example.com")], ReturnOne, new FleetOptions(), CancellationToken.None, channel.Writer);

		// Act
		run.Start();
		await run.WaitAsync();
		InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(() => run.Results);
		FleetResult<int> streamed = await channel.Reader.ReadAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains("stream", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(FleetOutcome.Succeeded, streamed.Outcome);
		Assert.Equal(1, streamed.Value);
	}

	/// <summary>
	/// Verifies the result of a target whose call ended well, and whose worker has not recorded the result yet, when the run is cancelled: it is reported as succeeded with the value the client returned (eight, where the operation
	/// returned seven) and without the flag of the cancelled close, because nothing was left to close. The cancellation lands at the one point where that state can be reached on purpose: the read of the clock that the worker
	/// makes to measure the call, after the call ended and before the result is recorded.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Run_WhenTheCallEndedWellBeforeTheWorkerRecordedItAndTheRunIsCancelled_ReportsSucceededWithTheValueOfTheCallAndNoFlag()
	{
		// Arrange
		HookedTimeProvider time = new();
		using CancellationTokenSource abort = new();
		ScriptedClient client = new(async (operation, token) =>
		{
			time.RunOnNextTimestamp(abort.Cancel);
			int returned = await operation(null!, token);
			return returned + 1;
		});
		FleetRun<int> run = CreateRun(client, time, 1, static (_, _, _) => Task.FromResult(7), abort);

		// Act
		run.Start();
		await run.WaitAsync();
		await WaitUntilReleasedAsync(abort);

		// Assert
		FleetResult<int> result = Assert.Single(run.Results);
		Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
		Assert.True(result.Succeeded);
		Assert.Equal(8, result.Value);
		Assert.Null(result.Error);
		Assert.False(result.CloseCancelled);
		Assert.NotNull(result.StartedAt);
	}

	/// <summary>
	/// Verifies the result of a target whose call ended badly (the operation threw), and whose worker has not recorded the result yet, when the run is cancelled: it is reported as cancelled, with no value, no error and no
	/// flag, as a target is whose call is cut short by the cancellation. The cancellation lands at the read of the clock that the worker makes to measure the call, after the call ended and before the result is recorded.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Run_WhenTheCallEndedBadlyBeforeTheWorkerRecordedItAndTheRunIsCancelled_ReportsCancelledWithoutAValue()
	{
		// Arrange
		HookedTimeProvider time = new();
		using CancellationTokenSource abort = new();
		ScriptedClient client = new(async (operation, token) =>
		{
			time.RunOnNextTimestamp(abort.Cancel);
			return await operation(null!, token);
		});
		FleetRun<int> run = CreateRun(client, time, 1, static (_, _, _) => Task.FromException<int>(new InvalidOperationException("The operation failed.")), abort);

		// Act
		run.Start();
		await run.WaitAsync();
		await WaitUntilReleasedAsync(abort);

		// Assert
		FleetResult<int> result = Assert.Single(run.Results);
		Assert.Equal(FleetOutcome.Cancelled, result.Outcome);
		Assert.False(result.Succeeded);
		Assert.Equal(0, result.Value);
		Assert.Null(result.Error);
		Assert.False(result.CloseCancelled);
		Assert.NotNull(result.StartedAt);
	}

	/// <summary>
	/// Verifies the result of a target whose operation returned and whose call then ended badly (a step after the operation failed), with the result not recorded yet when the run is cancelled: it is reported as cancelled with no
	/// value, no error and no flag, and not as succeeded with the seven the operation returned, because the call did not deliver that value. The cancellation lands at the read of the clock that the worker makes to measure the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Run_WhenTheCallFailedAfterTheOperationReturnedAndTheRunIsCancelled_ReportsCancelledWithoutTheValueTheOperationReturned()
	{
		// Arrange
		HookedTimeProvider time = new();
		using CancellationTokenSource abort = new();
		ScriptedClient client = new(async (operation, token) =>
		{
			time.RunOnNextTimestamp(abort.Cancel);
			_ = await operation(null!, token);
			throw new InvalidOperationException("A step after the operation failed.");
		});
		FleetRun<int> run = CreateRun(client, time, 1, static (_, _, _) => Task.FromResult(7), abort);

		// Act
		run.Start();
		await run.WaitAsync();
		await WaitUntilReleasedAsync(abort);

		// Assert
		FleetResult<int> result = Assert.Single(run.Results);
		Assert.Equal(FleetOutcome.Cancelled, result.Outcome);
		Assert.False(result.Succeeded);
		Assert.Equal(0, result.Value);
		Assert.Null(result.Error);
		Assert.False(result.CloseCancelled);
		Assert.NotNull(result.StartedAt);
	}

	/// <summary>
	/// Verifies that the results of a cancelled run do not change when the calls it gave up on end: the client of each target runs the operation (seven) and then waits, and returns eight once it is released. The results are read
	/// before the release and after every worker ended, and each is the very object that was read first, still succeeded with seven and the flag, so the late result of the call, with eight, was dropped and not written over the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Results_WhenTheCallsEndAfterTheCancellation_AreTheSameResultsAsBefore()
	{
		// Arrange
		const int TARGETS = 2;
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int returned = 0;
		using CancellationTokenSource abort = new();
		ScriptedClient client = new(async (operation, token) =>
		{
			_ = await operation(null!, token);
			_ = Interlocked.Increment(ref returned);
			await release.Task;
			return 8;
		});
		FleetRun<int> run = CreateRun(client, TimeProvider.System, TARGETS, static (_, _, _) => Task.FromResult(7), abort);
		run.Start();
		await FleetWait.UntilAsync(() => Volatile.Read(ref returned) == TARGETS, "the operations of both targets returned");

		// Act
		await abort.CancelAsync();
		await run.WaitAsync();
		IReadOnlyList<FleetResult<int>> before = run.Results;
		release.SetResult();
		await WaitUntilReleasedAsync(abort);
		IReadOnlyList<FleetResult<int>> after = run.Results;

		// Assert
		Assert.Equal(TARGETS, before.Count);
		Assert.Equal(TARGETS, after.Count);
		for (int index = 0; index < TARGETS; index++)
		{
			Assert.Same(before[index], after[index]);
			Assert.Equal(FleetOutcome.Succeeded, after[index].Outcome);
			Assert.Equal(7, after[index].Value);
			Assert.True(after[index].CloseCancelled);
		}
	}

	/// <summary>
	/// Verifies that a cancellation which finds the call of a target in a later attempt does not report what an earlier attempt returned. A host filter of the client can run the operation again when a step after it failed: the
	/// first attempt returns seven, the second is still running when the run is cancelled, so the target is cancelled with no value and no flag, not succeeded with the seven of the first attempt while the second is running.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Run_WhenTheCancellationFindsASecondAttemptOfTheCallRunning_DoesNotReportTheValueOfTheFirstAttempt()
	{
		// Arrange
		int attempts = 0;
		TaskCompletionSource secondAttemptRunning = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource abort = new();
		ScriptedClient client = new(async (operation, token) =>
		{
			_ = await operation(null!, token);
			return await operation(null!, token);
		});
		FleetRun<int> run = CreateRun(
			client,
			TimeProvider.System,
			1,
			async (_, _, token) =>
			{
				if (Interlocked.Increment(ref attempts) == 1)
				{
					return 7;
				}

				secondAttemptRunning.SetResult();
				await new TaskCompletionSource().Task.WaitAsync(token);
				return 9;
			},
			abort);
		run.Start();
		await secondAttemptRunning.Task.WaitAsync(TestContext.Current.CancellationToken);

		// Act
		await abort.CancelAsync();
		await run.WaitAsync();
		await WaitUntilReleasedAsync(abort);

		// Assert
		FleetResult<int> result = Assert.Single(run.Results);
		Assert.Equal(FleetOutcome.Cancelled, result.Outcome);
		Assert.Equal(0, result.Value);
		Assert.False(result.CloseCancelled);
		Assert.NotNull(result.StartedAt);
		Assert.Equal(2, attempts);
	}
}
