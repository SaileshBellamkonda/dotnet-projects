// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

#pragma warning disable GBNP0004 // the tests drive the experimental event stream

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The event stream on its own: its bounded buffer, the two overflow policies, each way it ends and its disposal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the cancellation source it is given and disposes it.")]
public sealed class DeviceEventStreamTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private readonly ScriptedEventSource<string> _source = new();

	private readonly ManualTimeProvider _time = new();

	private readonly List<Exception?> _ends = [];

	/// <summary>Verifies that the events arrive in order and that the stream completes when the source does.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task SourceEnd_CompletesTheStream_AfterItsEvents()
	{
		await using DeviceEventStream<string> stream = Start();
		_source.Emit("a", "b", "c");
		_source.Complete();

		Assert.Equal(["a", "b", "c"], await ReadAsync(stream));
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.Equal(3, stream.EventCount);
		Assert.Equal(0, stream.DroppedCount);
		Assert.Null(Assert.Single(_ends));
	}

	/// <summary>Verifies that a failure of the source is thrown after the events that arrived before it, and faults the completion.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task SourceFailure_IsThrownAfterTheEvents_AndFaultsTheCompletion()
	{
		await using DeviceEventStream<string> stream = Start();
		DeviceReadException fault = new("failure-fake");
		_source.Emit("a");
		_source.Fail(fault);

		List<string> read = [];
		DeviceReadException thrown = await Assert.ThrowsAsync<DeviceReadException>(() => ReadIntoAsync(stream, read, TestContext.Current.CancellationToken));

		Assert.Same(fault, thrown);
		Assert.Equal(["a"], read);
		Assert.Same(fault, await Assert.ThrowsAsync<DeviceReadException>(() => stream.Completion));
		Assert.Same(fault, Assert.Single(_ends));
	}

	/// <summary>Verifies that the stream fails with the failure that the end callback answers.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task EndCallback_DecidesTheFailureOfTheStream()
	{
		DeviceConnectionException classified = new("classified-fake");
		await using DeviceEventStream<string> stream = Start(ended: _ => ValueTask.FromResult<Exception?>(classified));
		_source.Complete();

		Assert.Same(classified, await Assert.ThrowsAsync<DeviceConnectionException>(() => stream.Completion));
		Assert.Same(classified, await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAsync(stream)));
	}

	/// <summary>Verifies that an end callback that fails faults the stream and does not reach the disposal.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task EndCallbackThatThrows_FaultsTheStream_AndNotTheDisposal()
	{
		DeviceEventStream<string> stream = Start(ended: static _ => throw new InvalidOperationException("end-fake"));

		await stream.DisposeAsync().AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken);

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => stream.Completion);
		Assert.Equal("end-fake", thrown.Message);
	}

	/// <summary>Verifies that the completion and the disposal wait for the end callback.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CompletionAndDisposal_WaitForTheEndCallback()
	{
		TaskCompletionSource<Exception?> end = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceEventStream<string> stream = Start(ended: _ => new ValueTask<Exception?>(end.Task));
		_source.Complete();
		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Task disposal = stream.DisposeAsync().AsTask();
		Assert.False(stream.Completion.IsCompleted);
		Assert.False(disposal.IsCompleted);

		end.SetResult(null);
		await disposal.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.True(stream.Completion.IsCompletedSuccessfully);
	}

	/// <summary>Verifies that a full buffer fails the stream by default, stops the source and keeps what the buffer holds.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FullBuffer_ByDefault_FailsTheStream_AndStopsTheSource()
	{
		await using DeviceEventStream<string> stream = Start(new DeviceStreamOptions { Capacity = 2 });

		_source.Emit("a", "b", "c", "d", "e");

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken));
		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);

		List<string> read = [];
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ReadIntoAsync(stream, read, TestContext.Current.CancellationToken));
		Assert.Equal(["a", "b"], read);
		Assert.Equal(0, stream.DroppedCount);
		_ = Assert.IsType<DeviceOutputLimitExceededException>(Assert.Single(_ends));
	}

	/// <summary>Verifies that <see cref="DeviceStreamOverflowPolicy.DropOldest"/> keeps the newest events and counts the rest.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FullBuffer_WithDropOldest_KeepsTheNewest_AndCountsTheDropped()
	{
		await using DeviceEventStream<string> stream = Start(new DeviceStreamOptions { Capacity = 2, OverflowPolicy = DeviceStreamOverflowPolicy.DropOldest });
		_source.Emit("a", "b", "c", "d", "e");
		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Equal(["d", "e"], await ReadAsync(stream));
		Assert.Equal(3, stream.DroppedCount);
		Assert.Equal(2, stream.EventCount);
	}

	/// <summary>Verifies that disposal stops the source, ends the stream once and may be repeated.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Disposal_StopsTheSource_EndsOnce_AndMayBeRepeated()
	{
		DeviceEventStream<string> stream = Start();

		await Task.WhenAll(stream.DisposeAsync().AsTask(), stream.DisposeAsync().AsTask()).WaitAsync(_bound, TestContext.Current.CancellationToken);
		await stream.DisposeAsync();

		Assert.True(stream.Completion.IsCompletedSuccessfully);
		Assert.True(_source.Stopped.IsCompleted);
		Assert.Null(Assert.Single(_ends));
	}

	/// <summary>Verifies that disposal ends a read that is waiting for an event.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Disposal_EndsAPendingRead()
	{
		DeviceEventStream<string> stream = Start();
		Task<List<string>> reading = ReadAsync(stream);
		Assert.False(reading.IsCompleted);

		await stream.DisposeAsync();

		Assert.Empty(await reading.WaitAsync(_bound, TestContext.Current.CancellationToken));
	}

	/// <summary>Verifies that the disposal of a stream whose source failed, and of one whose source fails while it stops, does not throw.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Disposal_NeverThrows()
	{
		DeviceEventStream<string> failed = Start();
		_source.Fail(new DeviceReadException("failure-fake"));
		_ = await Assert.ThrowsAsync<DeviceReadException>(() => failed.Completion);
		await failed.DisposeAsync();

		CancellationTokenSource cancellation = new();
		DeviceEventStream<string> stubborn = DeviceEventStream<string>.Start(
			FailingOnStopAsync(cancellation.Token), new DeviceStreamOptions(), cancellation, _time, static failure => ValueTask.FromResult(failure));

		await stubborn.DisposeAsync().AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.True(stubborn.Completion.IsCompletedSuccessfully);
	}

	/// <summary>Verifies that a canceled token of the caller ends the stream as canceled and not as if the source had ended it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CanceledToken_CancelsTheStream()
	{
		using CancellationTokenSource caller = new();
		await using DeviceEventStream<string> stream = Start(caller: caller);
		Task<List<string>> reading = ReadAsync(stream);

		await caller.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(_bound, TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken));
		Assert.True(stream.Completion.IsCanceled);
		Assert.True(_source.Stopped.IsCompleted);
		_ = Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(_ends));
	}

	/// <summary>Verifies that a source which ends normally when it is canceled still gives a canceled stream.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CanceledToken_OfASourceThatJustEnds_CancelsTheStream()
	{
		using CancellationTokenSource caller = new();
		CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
		await using DeviceEventStream<string> stream = DeviceEventStream<string>.Start(
			EndingOnCancelAsync(cancellation.Token), new DeviceStreamOptions(), cancellation, _time, static failure => ValueTask.FromResult(failure));

		await caller.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken));
	}

	/// <summary>Verifies that the token of a read cancels that read and leaves the stream open.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CanceledReadToken_EndsTheReadOnly()
	{
		await using DeviceEventStream<string> stream = Start();
		using CancellationTokenSource read = new();
		Task<List<string>> reading = ReadIntoAsync(stream, [], read.Token);

		await read.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(_bound, TestContext.Current.CancellationToken));
		Assert.False(stream.Completion.IsCompleted);
		Assert.False(_source.Stopped.IsCompleted);
	}

	/// <summary>Verifies that the events of a stream are read once.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task SecondReader_IsRefused()
	{
		await using DeviceEventStream<string> stream = Start();
		_source.Complete();
		_ = await ReadAsync(stream);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(stream));
	}

	/// <summary>Verifies that a stream with an idle timeout fails once no event arrived for that long, and that each event starts the wait anew.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task IdleTimeout_FailsAStreamWithoutEvents_AndEachEventStartsItAnew()
	{
		await using DeviceEventStream<string> stream = Start(new DeviceStreamOptions { IdleTimeout = TimeSpan.FromSeconds(10) });
		await using IAsyncEnumerator<string> events = stream.ReadAllAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);

		// Each event is read before the clock moves, so the pump has started the wait anew by then.
		await ReadNextAsync("a");
		_time.Advance(TimeSpan.FromSeconds(9));
		await ReadNextAsync("b");
		_time.Advance(TimeSpan.FromSeconds(9));
		await ReadNextAsync("c");

		_time.Advance(TimeSpan.FromSeconds(10));

		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken));
		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.Equal(0, _time.LiveTimerCount);

		async Task ReadNextAsync(string expected)
		{
			_source.Emit(expected);
			Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken));
			Assert.Equal(expected, events.Current);
		}
	}

	/// <summary>Verifies that a failure nobody looks at is not reported as an unobserved task exception.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FailureThatNobodyReads_IsNotUnobserved()
	{
		string marker = Guid.NewGuid().ToString();
		bool unobserved = false;
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args) =>
			unobserved |= args.Exception.InnerExceptions.Any(inner => inner.Message == marker);

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			await FailAndForgetAsync(marker);
			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(unobserved);
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	/// <summary>Verifies the defaults and the bounds of the options.</summary>
	[Fact]
	public void Options_HaveDefaults_AndBounds()
	{
		DeviceStreamOptions options = new();

		Assert.Equal(256, options.Capacity);
		Assert.Equal(DeviceStreamOverflowPolicy.Fail, options.OverflowPolicy);
		Assert.Null(options.IdleTimeout);
		Assert.Equal(1, new DeviceStreamOptions { Capacity = 1 }.Capacity);
		Assert.Equal(DeviceStreamOptions.MAX_CAPACITY, new DeviceStreamOptions { Capacity = DeviceStreamOptions.MAX_CAPACITY }.Capacity);

		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceStreamOptions { Capacity = 0 });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { Capacity = DeviceStreamOptions.MAX_CAPACITY + 1 });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceStreamOptions { OverflowPolicy = (DeviceStreamOverflowPolicy)2 });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceStreamOptions { IdleTimeout = TimeSpan.Zero });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceStreamOptions { IdleTimeout = TimeSpan.FromMilliseconds(-1) });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceStreamOptions { IdleTimeout = TimeSpan.FromMilliseconds(int.MaxValue + 1L) });
	}

	private static Task<List<string>> ReadAsync(DeviceEventStream<string> stream) => ReadIntoAsync(stream, [], TestContext.Current.CancellationToken);

	private static async Task<List<string>> ReadIntoAsync(DeviceEventStream<string> stream, List<string> into, CancellationToken cancellationToken)
	{
		await foreach (string item in stream.ReadAllAsync(cancellationToken))
		{
			into.Add(item);
		}

		return into;
	}

	private static async IAsyncEnumerable<string> FailingOnStopAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
		}
		catch (OperationCanceledException)
		{
			throw new InvalidOperationException("stop-fake");
		}

		yield return "never";
	}

	private static async IAsyncEnumerable<string> EndingOnCancelAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using CancellationTokenRegistration registration = cancellationToken.Register(() => canceled.SetResult());
		await canceled.Task;
		yield break;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task FailAndForgetAsync(string marker)
	{
		DeviceEventStream<string> stream = Start();
		_source.Fail(new DeviceReadException(marker));

		// The wait observes nothing of the stream's own tasks.
		_ = await Task.WhenAny(stream.Completion).WaitAsync(_bound, TestContext.Current.CancellationToken);
	}

	private DeviceEventStream<string> Start(
		DeviceStreamOptions? options = null,
		Func<Exception?, ValueTask<Exception?>>? ended = null,
		CancellationTokenSource? caller = null)
	{
		CancellationTokenSource cancellation = caller is null ? new() : CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
		return DeviceEventStream<string>.Start(
			_source.ReadAsync(cancellation.Token),
			options ?? new DeviceStreamOptions(),
			cancellation,
			_time,
			ended ?? (failure =>
			{
				_ends.Add(failure);
				return ValueTask.FromResult(failure);
			}));
	}
}
