// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="BoundedCloser"/>: the bounded, never-throwing close that keeps a blocked transport teardown from holding a caller (and its device slot) forever.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BoundedCloserTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private readonly CapturingLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private BoundedCloser NewCloser(TimeSpan? limit = null, Action<string>? onAbandoned = null) =>
		new(limit ?? _limit, _time, _logger, "sw01.example.com", 2222, "cisco_ios", onAbandoned);

	private static void Consume(ValueTask<bool> task) => _ = task;

	private static void WaitUntil(Func<bool> condition) =>
		Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(30)), "The condition was not reached.");

	#region RunAsync

	/// <summary>
	/// Verifies that a teardown that finishes is reported as finished and logs nothing.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTeardownCompletes_ReturnsTrueWithoutWarning()
	{
		// Arrange
		BoundedCloser closer = NewCloser();
		int ran = 0;

		// Act
		bool finished = await closer.RunAsync(() => Interlocked.Increment(ref ran));

		// Assert
		Assert.True(finished);
		Assert.Equal(1, ran);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that an asynchronous teardown that finishes at once completes the close synchronously: no thread switch, no timer, and therefore
	/// no way for a fake clock that another test party advances to turn it into an abandonment.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAnAsynchronousTeardownFinishesAtOnce_CompletesSynchronously()
	{
		// Arrange
		BoundedCloser closer = NewCloser();
		int ran = 0;

		// Act
		ValueTask<bool> close = closer.RunAsync(() =>
		{
			ran++;
			return Task.CompletedTask;
		});
		_time.Advance(TimeSpan.FromDays(1));

		// Assert
		Assert.True(close.IsCompletedSuccessfully);
		Assert.True(await close);
		Assert.Equal(1, ran);
		Assert.Empty(_logger.Entries);
		Assert.Equal(0, closer.RunningCount);
	}

	/// <summary>
	/// Verifies that a teardown that throws is treated as finished and the failure does not reach the caller.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTeardownThrows_ReturnsTrueAndDoesNotThrow()
	{
		// Arrange
		BoundedCloser closer = NewCloser();

		// Act
		Action failing = static () => throw new InvalidOperationException("close failed");
		bool synchronous = await closer.RunAsync(failing);
		bool asynchronous = await closer.RunAsync(static () => Task.FromException(new InvalidOperationException("close failed")));

		// Assert
		Assert.True(synchronous);
		Assert.True(asynchronous);
		Assert.Empty(_logger.Entries);
		Assert.Equal(0, closer.RunningCount);
	}

	/// <summary>
	/// Verifies that a teardown that never returns is abandoned exactly when the limit elapses on the fake clock, with one warning that names
	/// only the endpoint and the device type, and that the abandonment callback runs once.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTeardownNeverCompletes_IsAbandonedAtTheLimitWithOneWarning()
	{
		// Arrange
		List<string> abandoned = [];
		BoundedCloser closer = NewCloser(onAbandoned: abandoned.Add);
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ValueTask<bool> close = closer.RunAsync(() => never.Task);
		_time.Advance(_limit - TimeSpan.FromMilliseconds(1));
		Assert.False(close.IsCompleted);
		Assert.Empty(_logger.Entries);
		_time.Advance(TimeSpan.FromMilliseconds(1));
		bool finished = await close;

		// Assert
		Assert.False(finished);
		CapturedLog warning = Assert.Single(_logger.Entries);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Contains("sw01.example.com:2222", warning.Message, StringComparison.Ordinal);
		Assert.Contains("cisco_ios", warning.Message, StringComparison.Ordinal);
		Assert.Contains("10 seconds", warning.Message, StringComparison.Ordinal);
		Assert.Equal("cisco_ios", Assert.Single(abandoned));

		never.SetResult();
		WaitUntil(() => closer.RunningCount == 0);
	}

	/// <summary>
	/// Verifies that the failure of a teardown that was abandoned and fails only later is swallowed inside its own task: the task finishes normally
	/// (so nothing can become an unobserved task exception) and no second warning is logged.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAnAbandonedTeardownFailsLater_TheFailureIsSwallowed()
	{
		// Arrange
		BoundedCloser closer = NewCloser();
		TaskCompletionSource late = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ValueTask<bool> close = closer.RunAsync(() => late.Task);
		_time.Advance(_limit);
		Assert.False(await close);
		WaitUntil(() => closer.RunningCount == 1);

		// Act
		late.SetException(new InvalidOperationException("late failure of the abandoned close"));

		// Assert
		WaitUntil(() => closer.RunningCount == 0);
		Assert.Single(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a failing abandonment callback cannot turn an abandoned close into an exception.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheAbandonmentCallbackThrows_StillReturnsFalse()
	{
		// Arrange
		BoundedCloser closer = NewCloser(onAbandoned: static _ => throw new InvalidOperationException("metrics failed"));
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ValueTask<bool> close = closer.RunAsync(() => never.Task);

		// Act
		_time.Advance(_limit);

		// Assert
		Assert.False(await close);
		never.SetResult();
		WaitUntil(() => closer.RunningCount == 0);
	}

	/// <summary>
	/// Verifies that a teardown that blocks its thread synchronously (the shape of a synchronous close) does not stall the caller: the wait is on the clock, not on the teardown.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTeardownBlocksItsThread_TheCallerIsStillReleasedAtTheLimit()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		BoundedCloser closer = NewCloser();
		ValueTask<bool> close = closer.RunAsync(() => release.Wait(Ct));

		// Act
		_time.Advance(_limit);
		bool finished = await close;
		release.Set();

		// Assert
		Assert.False(finished);
		WaitUntil(() => closer.RunningCount == 0);
	}

	/// <summary>
	/// Verifies argument validation of the entry points.
	/// </summary>
	[Fact]
	public void RunAsync_WithNullArguments_Throws()
	{
		// Arrange
		BoundedCloser closer = NewCloser();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new BoundedCloser(null!));
		Assert.Throws<ArgumentNullException>(() => Consume(closer.RunAsync((Action)null!)));
		Assert.Throws<ArgumentNullException>(() => Consume(closer.RunAsync((Func<Task>)null!)));
		Assert.Throws<ArgumentNullException>(() => Consume(closer.DisposeAllAsync(null!)));
		Assert.Throws<ArgumentNullException>(() => closer.RunDetached(null!));
	}

	/// <summary>
	/// Verifies that the public constructor refuses a missing host or device type at once, because both are named in the warning of an abandoned close and a
	/// transport package outside the core passes them.
	/// </summary>
	[Fact]
	public void Constructor_WithANullHostOrDeviceType_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new BoundedCloser(_limit, _time, _logger, null!, 2222, "cisco_ios"));
		Assert.Throws<ArgumentNullException>(() => new BoundedCloser(_limit, _time, _logger, "sw01.example.com", 2222, null!));
	}

	#endregion

	#region Limit

	/// <summary>
	/// Verifies that a limit that is not a positive, representable wait is replaced by the default, so a close is never unbounded.
	/// </summary>
	/// <param name="milliseconds">The configured limit in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5000)]
	[InlineData((long)int.MaxValue + 1)]
	public void Limit_WhenNotAPositiveRepresentableWait_FallsBackToTheDefault(long milliseconds)
	{
		// Act
		BoundedCloser closer = NewCloser(TimeSpan.FromMilliseconds(milliseconds));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(10), closer.Limit);
	}

	/// <summary>
	/// Verifies that the closer created from resolved connection options takes the limit, the clock, the logger, and the callback from them.
	/// </summary>
	[Fact]
	public async Task Constructor_WithConnectionOptions_UsesTheirLimitClockLoggerAndCallback()
	{
		// Arrange
		List<string> abandoned = [];
		DeviceConnectionOptions options = new()
		{
			Host = "core01",
			Port = 830,
			DeviceType = "juniper_junos",
			Transport = TransportDescriptor.ForSshLike(),
			SessionCloseTimeout = TimeSpan.FromSeconds(3),
			TimeProvider = _time,
			Logger = _logger,
			OnSessionCloseAbandoned = abandoned.Add,
		};
		BoundedCloser closer = new(options);
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ValueTask<bool> close = closer.RunAsync(() => never.Task);

		// Act
		_time.Advance(TimeSpan.FromSeconds(3));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(3), closer.Limit);
		Assert.False(await close);
		Assert.Contains("core01:830", Assert.Single(_logger.Entries).Message, StringComparison.Ordinal);
		Assert.Equal("juniper_junos", Assert.Single(abandoned));
		never.SetResult();
		WaitUntil(() => closer.RunningCount == 0);
	}

	#endregion

	#region DisposeAllAsync

	/// <summary>
	/// Verifies that every resource is disposed in order, that a <see langword="null"/> entry is skipped, and that a resource that throws does not stop the ones after it.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the resources passes to DisposeAllAsync, which disposes each of them.")]
	public async Task DisposeAllAsync_DisposesEveryResourceInOrderDespiteFailures()
	{
		// Arrange
		List<string> order = [];
		BoundedCloser closer = NewCloser();

		// Act
		bool finished = await closer.DisposeAllAsync(
			new RecordingDisposable("first", order),
			null,
			new RecordingDisposable("second", order, throws: true),
			new RecordingDisposable("third", order));

		// Assert
		Assert.True(finished);
		Assert.Equal(["first", "second", "third"], order);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a resource whose disposal blocks abandons the sequence at the limit, and that the resources after it are not left open:
	/// they are disposed from other threads (each on its own task) while the blocked one is still blocked, and are not disposed a second time
	/// when the blocked one finally returns.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the resources passes to DisposeAllAsync, which disposes each of them.")]
	public async Task DisposeAllAsync_WhenAResourceBlocks_IsAbandonedAndTheRemainingOnesAreForceClosed()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		using ManualResetEventSlim started = new();
		List<string> order = [];
		BoundedCloser closer = NewCloser();
		ValueTask<bool> close = closer.DisposeAllAsync(
			new RecordingDisposable("first", order),
			new BlockingDisposable(started, release),
			new RecordingDisposable("third", order),
			new BlockingDisposable(started, release),
			new RecordingDisposable("fifth", order));
		Assert.True(started.Wait(TimeSpan.FromSeconds(30), Ct));

		// Act
		_time.Advance(_limit);
		bool finished = await close;

		// Assert: the ones after the blocked resource were disposed although the blocked one has not returned.
		Assert.False(finished);
		Assert.Single(_logger.Entries);
		WaitUntil(() => { lock (order) { return order.Count == 3; } });
		release.Set();
		WaitUntil(() => closer.RunningCount == 0);
		Assert.Equal(["fifth", "first", "third"], order.Order(StringComparer.Ordinal));
	}

	#endregion

	#region RunDetached

	/// <summary>
	/// Verifies that a detached teardown runs on another thread without the caller waiting for it, and that its failure is swallowed.
	/// </summary>
	[Fact]
	public async Task RunDetached_ReturnsAtOnceRunsTheTeardownAndSwallowsItsFailure()
	{
		// Arrange
		BoundedCloser closer = NewCloser();
		using ManualResetEventSlim release = new();
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		closer.RunDetached(() =>
		{
			started.SetResult();
			release.Wait(Ct);
			throw new InvalidOperationException("close failed");
		});
		await started.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(1, closer.RunningCount);
		release.Set();
		WaitUntil(() => closer.RunningCount == 0);
		Assert.Empty(_logger.Entries);
	}

	#endregion

	private sealed class RecordingDisposable(string name, List<string> order, bool throws = false) : IDisposable
	{
		public void Dispose()
		{
			lock (order)
			{
				order.Add(name);
			}

			if (throws)
			{
				throw new InvalidOperationException("dispose failed");
			}
		}
	}

	private sealed class BlockingDisposable(ManualResetEventSlim started, ManualResetEventSlim release) : IDisposable
	{
		public void Dispose()
		{
			started.Set();
			release.Wait();
		}
	}
}
