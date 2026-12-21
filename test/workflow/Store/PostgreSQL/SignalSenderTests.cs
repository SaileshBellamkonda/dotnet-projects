// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves how the signal sender combines signals: one send at a time, equal pairs once and in the order raised, and a
/// change payload the feed cannot read in place of whatever was dropped or failed, so that watchers read again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SignalSenderTests
{
	private const string WORK = "work";

	private const string CHANGE = "change";

	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

	private static readonly (string Channel, string Payload) _resync = (CHANGE, SignalSender.RESYNC_PAYLOAD);

	private readonly ConcurrentQueue<Exception> _failures = new();

	/// <summary>Verifies that signals raised while a send is in flight leave together in the next one, each pair once and in the order first raised.</summary>
	[Fact]
	public async Task Enqueue_WhileASendIsInFlight_LeavesInTheNextSendOnceEachInTheOrderRaised()
	{
		StubTransport transport = new();
		TaskCompletionSource first = transport.Hold();
		await using SignalSender sender = Sender(transport);

		sender.Enqueue((CHANGE, "a"));
		IReadOnlyList<(string, string)> sent = await transport.NextAsync();
		sender.Enqueue((CHANGE, "c"), (WORK, ""));
		sender.Enqueue((CHANGE, "b"), (CHANGE, "c"), (WORK, "c"));
		sender.Enqueue((WORK, ""));
		Assert.False(transport.HasNext);
		first.SetResult();

		Assert.Equal([(CHANGE, "a")], sent);
		Assert.Equal([(CHANGE, "c"), (WORK, ""), (CHANGE, "b"), (WORK, "c")], await transport.NextAsync());
	}

	/// <summary>Verifies that a pair already sent is sent again when it is raised again.</summary>
	[Fact]
	public async Task Enqueue_APairThatWasSent_SendsItAgain()
	{
		StubTransport transport = new();
		await using SignalSender sender = Sender(transport);

		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((CHANGE, "a"));

		Assert.Equal([(CHANGE, "a")], await transport.NextAsync());
	}

	/// <summary>Verifies that signals beyond the capacity are dropped and replaced by one payload the change feed cannot read.</summary>
	[Fact]
	public async Task Enqueue_BeyondTheCapacity_EndsTheSendWithAPayloadTheFeedCannotRead()
	{
		StubTransport transport = new();
		TaskCompletionSource first = transport.Hold();
		await using SignalSender sender = Sender(transport, capacity: 2);

		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((CHANGE, "b"), (CHANGE, "c"), (CHANGE, "d"), (CHANGE, "e"), (CHANGE, "b"));
		first.SetResult();

		Assert.Equal([(CHANGE, "b"), (CHANGE, "c"), _resync], await transport.NextAsync());
		// The broker answers a payload it cannot read with ResyncRequired.
		Assert.Null(ChangeNotifications.TryParse(SignalSender.RESYNC_PAYLOAD));
	}

	/// <summary>Verifies that a failed send is reported and followed, with no new signal, by the unreadable payload until a send succeeds.</summary>
	[Fact]
	public async Task Enqueue_WhenSendsFail_SendsTheUnreadablePayloadUntilOneSucceeds()
	{
		StubTransport transport = new() { Failures = 2 };
		await using SignalSender sender = Sender(transport, retryDelay: TimeSpan.FromMilliseconds(10));

		sender.Enqueue((CHANGE, "a"));

		Assert.Equal([(CHANGE, "a")], await transport.NextAsync());
		Assert.Equal([_resync], await transport.NextAsync());
		Assert.Equal([_resync], await transport.NextAsync());
		await sender.FlushAsync(TestContext.Current.CancellationToken);
		Assert.False(transport.HasNext);
		Assert.Equal(2, _failures.Count);
	}

	/// <summary>Verifies that disposal sends what waits behind the send in flight.</summary>
	[Fact]
	public async Task DisposeAsync_WithSignalsPending_SendsThem()
	{
		StubTransport transport = new();
		TaskCompletionSource first = transport.Hold();
		SignalSender sender = Sender(transport);
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((CHANGE, "b"));

		Task disposal = sender.DisposeAsync().AsTask();
		Assert.False(disposal.IsCompleted);
		first.SetResult();
		await disposal.WaitAsync(_wait, TestContext.Current.CancellationToken);

		Assert.Equal([(CHANGE, "b")], await transport.NextAsync());
	}

	/// <summary>Verifies that disposal gives up on a send that neither completes nor observes cancellation, and reports it.</summary>
	[Fact]
	public async Task DisposeAsync_WhenASendNeverCompletes_ReturnsAfterTheFlushTimeout()
	{
		StubTransport transport = new();
		_ = transport.Hold();
		SignalSender sender = Sender(transport, flushTimeout: TimeSpan.FromMilliseconds(50));
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();

		await sender.DisposeAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken);

		Assert.IsType<TimeoutException>(Assert.Single(_failures));
	}

	/// <summary>Verifies that disposal does not sit out the delay after a failed send, and tries once more before it gives up.</summary>
	[Fact]
	public async Task DisposeAsync_AfterAFailedSend_TriesOnceMoreWithoutWaiting()
	{
		StubTransport transport = new() { Failures = int.MaxValue };
		SignalSender sender = Sender(transport, retryDelay: TimeSpan.FromHours(1));
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();

		await sender.DisposeAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken);

		Assert.Equal([_resync], await transport.NextAsync());
		Assert.False(transport.HasNext);
	}

	/// <summary>Verifies that a flush waits for the pending signals and that the sender keeps working after it.</summary>
	[Fact]
	public async Task FlushAsync_WithSignalsPending_CompletesOnceTheyAreSentAndKeepsSending()
	{
		StubTransport transport = new();
		TaskCompletionSource first = transport.Hold();
		await using SignalSender sender = Sender(transport);
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((CHANGE, "b"));

		Task flush = sender.FlushAsync(TestContext.Current.CancellationToken);
		Assert.False(flush.IsCompleted);
		first.SetResult();
		await flush.WaitAsync(_wait, TestContext.Current.CancellationToken);

		Assert.Equal([(CHANGE, "b")], await transport.NextAsync());
		sender.Enqueue((CHANGE, "c"));
		Assert.Equal([(CHANGE, "c")], await transport.NextAsync());
	}

	/// <summary>Verifies that a signal raised after disposal is dropped without an error: the write it follows has committed.</summary>
	[Fact]
	public async Task Enqueue_AfterDisposal_DropsTheSignal()
	{
		StubTransport transport = new();
		SignalSender sender = Sender(transport);
		await sender.DisposeAsync();

		sender.Enqueue((CHANGE, "a"));
		await sender.FlushAsync(TestContext.Current.CancellationToken);

		Assert.False(transport.HasNext);
	}

	/// <summary>Verifies that signals may be marked lost with nothing waiting: the unreadable payload is sent by itself.</summary>
	[Fact]
	public async Task MarkLost_WithNothingPending_SendsTheUnreadablePayload()
	{
		StubTransport transport = new();
		await using SignalSender sender = Sender(transport);

		sender.MarkLost();

		Assert.Equal([_resync], await transport.NextAsync());
	}

	/// <summary>Verifies that signals already waiting leave first, and the unreadable payload ends the same batch.</summary>
	[Fact]
	public async Task MarkLost_WithSignalsPending_EndsTheBatchWithTheUnreadablePayload()
	{
		StubTransport transport = new();
		TaskCompletionSource first = transport.Hold();
		await using SignalSender sender = Sender(transport);
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((WORK, "x"));

		sender.MarkLost();
		first.SetResult();

		Assert.Equal([(WORK, "x"), _resync], await transport.NextAsync());
	}

	/// <summary>Verifies that nothing is sent for a mark made after disposal.</summary>
	[Fact]
	public async Task MarkLost_AfterDisposal_SendsNothing()
	{
		StubTransport transport = new();
		SignalSender sender = Sender(transport);
		await sender.DisposeAsync();

		sender.MarkLost();
		await sender.FlushAsync(TestContext.Current.CancellationToken);

		Assert.False(transport.HasNext);
	}

	/// <summary>Verifies that a failure callback that throws does not stop the sending: it would leave the pump marked as running, and no later signal would start one.</summary>
	[Fact]
	public async Task Enqueue_WhenTheFailureCallbackThrows_StillSendsTheUnreadablePayloadAndLaterSignals()
	{
		StubTransport transport = new() { Failures = 1 };
		await using SignalSender sender = Sender(transport, retryDelay: TimeSpan.FromMilliseconds(10), onSendFailed: static _ => throw new InvalidOperationException("callback failed"));

		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		Assert.Equal([_resync], await transport.NextAsync());
		await sender.FlushAsync(TestContext.Current.CancellationToken);
		sender.Enqueue((CHANGE, "b"));

		Assert.Equal([(CHANGE, "b")], await transport.NextAsync());
	}

	/// <summary>Verifies that a pump that ends by an unexpected error is reported, tells the watchers to read again and is replaced by the next signal.</summary>
	[Fact]
	public async Task Enqueue_AfterThePumpEndedByAnUnexpectedError_StartsANewOne()
	{
		// A delay below minus one millisecond is refused by Task.Delay: an error that no send raised.
		StubTransport transport = new() { Failures = 1 };
		await using SignalSender sender = Sender(transport, retryDelay: TimeSpan.FromSeconds(-5));
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		await sender.FlushAsync(TestContext.Current.CancellationToken);

		sender.Enqueue((CHANGE, "b"));

		Assert.Equal([(CHANGE, "b"), _resync], await transport.NextAsync());
		Assert.Contains(_failures, static failure => failure is ArgumentOutOfRangeException);
	}

	/// <summary>Verifies that a send which starts after disposal began, and fails, is tried once more, as the disposal promises.</summary>
	[Fact]
	public async Task DisposeAsync_WhenTheFirstSendAfterItBeganFails_TriesOnceMore()
	{
		StubTransport transport = new() { FailWhen = static batch => batch.Contains((CHANGE, "b")) };
		TaskCompletionSource first = transport.Hold();
		SignalSender sender = Sender(transport);
		sender.Enqueue((CHANGE, "a"));
		_ = await transport.NextAsync();
		sender.Enqueue((CHANGE, "b"));

		Task disposal = sender.DisposeAsync().AsTask();
		first.SetResult();
		await disposal.WaitAsync(_wait, TestContext.Current.CancellationToken);

		Assert.Equal([(CHANGE, "b")], await transport.NextAsync());
		Assert.Equal([_resync], await transport.NextAsync());
		Assert.False(transport.HasNext);
	}

	private SignalSender Sender(StubTransport transport, int capacity = 100, TimeSpan? retryDelay = null, TimeSpan? flushTimeout = null, Action<Exception>? onSendFailed = null)
		=> new(transport, CHANGE, onSendFailed ?? _failures.Enqueue, capacity, retryDelay, flushTimeout ?? _wait);

	/// <summary>Records each batch; can hold the next send until released, ignoring cancellation, or fail a number of sends.</summary>
	private sealed class StubTransport : ISignalTransport
	{
		private readonly System.Threading.Channels.Channel<IReadOnlyList<(string, string)>> _sent =
			System.Threading.Channels.Channel.CreateUnbounded<IReadOnlyList<(string, string)>>();

		private TaskCompletionSource? _hold;

		internal int Failures { get; set; }

		internal Func<IReadOnlyList<(string, string)>, bool>? FailWhen { get; set; }

		internal bool HasNext => _sent.Reader.TryPeek(out _);

		internal TaskCompletionSource Hold() => _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		internal async Task<IReadOnlyList<(string, string)>> NextAsync()
			=> await _sent.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);

		public async Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default)
		{
			TaskCompletionSource? hold = Interlocked.Exchange(ref _hold, null);
			_ = _sent.Writer.TryWrite([.. signals]);
			if (hold is not null)
			{
				await hold.Task.ConfigureAwait(false);
			}

			if (FailWhen?.Invoke([.. signals]) == true || Failures > 0)
			{
				Failures = Math.Max(0, Failures - 1);
				throw new InvalidOperationException("send failed");
			}
		}
	}
}
