// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using static GoldBull.NetTiller.Testing.Contracts.TransportContractSupport;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class TransportContractScenarios
{
	private static Task PeerCloseEndsTheTransportAndReleasesAPendingWaitAsync(ITransportContractHarness harness, CancellationToken cancellationToken) =>
		PeerEndsTheConnectionAsync(harness, static (peer, token) => peer.CloseAsync(token), cancellationToken);

	private static Task PeerDropEndsTheTransportAndReleasesAPendingWaitAsync(ITransportContractHarness harness, CancellationToken cancellationToken) =>
		PeerEndsTheConnectionAsync(harness, static (peer, token) => peer.DropAsync(token), cancellationToken);

	private static async Task PeerEndsTheConnectionAsync(ITransportContractHarness harness, Func<ITransportContractPeer, CancellationToken, ValueTask> end, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		Task<bool>? pending = null;
		if (harness.Capabilities.WaitsInRealTime)
		{
			pending = session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask();
			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
		}

		await end(session.Peer, cancellationToken).ConfigureAwait(false);

		bool data = pending is not null
			? await ContractCheck.CompletesWithinAsync(pending, Release, "the pending WaitForDataAsync after the device ended the connection", cancellationToken).ConfigureAwait(false)
			: await ContractCheck.CompletesWithinAsync(session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask(), Release, "WaitForDataAsync after the device ended the connection", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(data, "WaitForDataAsync after the device ended the connection with nothing sent: expected false.");
		ContractCheck.True(await PollAsync(() => !session.Transport.IsAlive, Release, cancellationToken).ConfigureAwait(false), "IsAlive stayed true for 10 s after the device ended the connection.");
	}

	private static async Task PeerCloseLeavesTheOutputSentBeforeItReadableAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.SendAsync("farewell\r\n", cancellationToken).ConfigureAwait(false);
		await session.Peer.CloseAsync(cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, "farewell\r\n".Length, "the output sent before the close", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText("farewell\r\n", text, "the output sent before the device closed the connection");
		ContractCheck.True(await PollAsync(() => !session.Transport.IsAlive, Release, cancellationToken).ConfigureAwait(false), "IsAlive stayed true for 10 s after the device closed the connection.");
		bool more = await ContractCheck.CompletesWithinAsync(session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask(), Release, "WaitForDataAsync after the output was read and the connection is closed", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(more, "WaitForDataAsync with everything read and the connection closed: expected false at once.");
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable with everything read and the connection closed");
	}

	private static async Task WriteAfterThePeerClosedFailsWithTheDocumentedExceptionAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.CloseAsync(cancellationToken).ConfigureAwait(false);
		ContractCheck.True(await PollAsync(() => !session.Transport.IsAlive, Release, cancellationToken).ConfigureAwait(false), "IsAlive stayed true for 10 s after the device closed the connection.");
		Exception failure = await ContractCheck.ThrowsAnyWithinAsync(() => session.Transport.WriteAsync("late\n", cancellationToken).AsTask(), Arrival, "WriteAsync after the device closed the connection", cancellationToken).ConfigureAwait(false);

		ContractCheck.True(harness.Capabilities.IsWriteAfterCloseFailure(failure), $"WriteAsync after the device closed the connection failed with {failure.GetType().Name}, which is not the failure this implementation documents.");
	}

	private static async Task AbortReturnsAtOnceAndMarksTheTransportClosedAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		IAbortableTransport abortable = RequireAbortable(harness, session);
		long wall = Stopwatch.GetTimestamp();

		await ContractCheck.ReturnsWithinAsync(abortable.Abort, AtOnce, "Abort()", cancellationToken).ConfigureAwait(false);

		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), AtOnce, "Abort()");
		ContractCheck.False(session.Transport.IsAlive, "IsAlive right after Abort(): expected false.");
		bool data = await ContractCheck.CompletesWithinAsync(session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask(), AtOnce, "WaitForDataAsync after Abort()", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(data, "WaitForDataAsync after Abort() with nothing pending: expected false.");
		_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(() => session.Transport.WriteAsync("late\n", cancellationToken).AsTask(), AtOnce, "WriteAsync after Abort()", cancellationToken).ConfigureAwait(false);
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable after Abort() with nothing pending");
	}

	private static async Task AbortReleasesAPendingWaitAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.WaitsInRealTime, "The transport does not wait in real time: no wait can be pending.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		IAbortableTransport abortable = RequireAbortable(harness, session);
		Task<bool> pending = session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask();
		await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);

		abortable.Abort();

		bool data = await ContractCheck.CompletesWithinAsync(pending, Release, "the pending WaitForDataAsync after Abort()", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(data, "The pending WaitForDataAsync that Abort() released: expected false.");
	}

	private static async Task AbortKeepsTheOutputThatArrivedBeforeItAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		IAbortableTransport abortable = RequireAbortable(harness, session);

		await session.Peer.SendAsync("before\r\n", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(await WaitForDataAsync(session, Arrival, cancellationToken).ConfigureAwait(false), "WaitForDataAsync with text on its way: expected true.");
		abortable.Abort();

		ContractCheck.EqualText("before\r\n", session.Transport.ReadAvailable(), "the output that arrived before Abort()");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The scenario counts whatever Abort() throws on any thread.")]
	private static async Task AbortIsIdempotentFromManyThreadsAndNeverThrowsAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		IAbortableTransport abortable = RequireAbortable(harness, session);
		List<Exception> failures = [];

		await ContractCheck.ReturnsWithinAsync(
			() =>
			{
				_ = Parallel.For(0, 16, _ =>
				{
					try
					{
						abortable.Abort();
					}
					catch (Exception ex)
					{
						lock (failures)
						{
							failures.Add(ex);
						}
					}
				});
			},
			AtOnce,
			"sixteen concurrent Abort() calls",
			cancellationToken).ConfigureAwait(false);
		abortable.Abort();

		ContractCheck.Equal(0, failures.Count, "the number of Abort() calls that threw");
		ContractCheck.False(session.Transport.IsAlive, "IsAlive after Abort(): expected false.");
		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "DisposeAsync after Abort()", cancellationToken).ConfigureAwait(false);
	}

	private static async Task AbortFreesAWriteBlockedByAStalledPeerAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStalledPeer, "The peer cannot stop reading.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		IAbortableTransport abortable = RequireAbortable(harness, session);

		await session.Peer.PauseReadingAsync(cancellationToken).ConfigureAwait(false);
		Task blocked = await BlockAWriteAsync(session, cancellationToken).ConfigureAwait(false);
		await ContractCheck.ReturnsWithinAsync(abortable.Abort, AtOnce, "Abort() while a write is blocked", cancellationToken).ConfigureAwait(false);

		await ContractCheck.CompletesWithinAsync(Settle(blocked), Release, "the write that was blocked when Abort() was called", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(session.Transport.IsAlive, "IsAlive after Abort(): expected false.");
	}

	private static async Task DisposeIsIdempotentAndConcurrentCallsAllCompleteAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		TimeSpan bound = harness.Capabilities.CloseBound + CloseMargin;

		Task[] disposals = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() => session.Transport.DisposeAsync().AsTask(), cancellationToken))];
		await ContractCheck.DoesNotThrowAsync(() => ContractCheck.CompletesWithinAsync(Task.WhenAll(disposals), bound, "eight concurrent DisposeAsync calls", cancellationToken), "eight concurrent DisposeAsync calls").ConfigureAwait(false);
		await DisposeWithinAsync(session, bound, "a ninth DisposeAsync call", cancellationToken).ConfigureAwait(false);

		ContractCheck.False(session.Transport.IsAlive, "IsAlive after DisposeAsync: expected false.");
	}

	private static async Task DisposeReleasesAPendingWaitAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.WaitsInRealTime, "The transport does not wait in real time: no wait can be pending.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		Task<bool> pending = session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask();
		await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);

		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "DisposeAsync with a wait pending", cancellationToken).ConfigureAwait(false);

		bool data = await ContractCheck.CompletesWithinAsync(pending, Release, "the pending WaitForDataAsync after DisposeAsync", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(data, "The pending WaitForDataAsync that DisposeAsync released: expected false.");
	}

	private static async Task DisposeWithAStalledPeerCompletesWithinTheCloseLimitAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsStalledPeer, "The peer cannot stop reading.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.PauseReadingAsync(cancellationToken).ConfigureAwait(false);
		Task blocked = await BlockAWriteAsync(session, cancellationToken).ConfigureAwait(false);
		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "DisposeAsync while a write is blocked on a stalled peer", cancellationToken).ConfigureAwait(false);

		await ContractCheck.CompletesWithinAsync(Settle(blocked), Release, "the write that was blocked when the transport was disposed", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(session.Transport.IsAlive, "IsAlive after DisposeAsync: expected false.");
	}

	private static async Task DisposeAfterThePeerClosedCompletesAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.CloseAsync(cancellationToken).ConfigureAwait(false);
		_ = await PollAsync(() => !session.Transport.IsAlive, Release, cancellationToken).ConfigureAwait(false);

		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "DisposeAsync after the device closed the connection", cancellationToken).ConfigureAwait(false);
		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "a second DisposeAsync", cancellationToken).ConfigureAwait(false);
	}

	private static async Task AfterDisposeTheTransportIsClosedAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await DisposeWithinAsync(session, harness.Capabilities.CloseBound + CloseMargin, "DisposeAsync", cancellationToken).ConfigureAwait(false);

		ContractCheck.False(session.Transport.IsAlive, "IsAlive after DisposeAsync: expected false.");
		bool data = await ContractCheck.CompletesWithinAsync(session.Transport.WaitForDataAsync(Forever, cancellationToken).AsTask(), AtOnce, "WaitForDataAsync after DisposeAsync", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(data, "WaitForDataAsync after DisposeAsync with nothing pending: expected false.");
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable after DisposeAsync with nothing pending");
		Exception failure = await ContractCheck.ThrowsAnyWithinAsync(() => session.Transport.WriteAsync("late\n", cancellationToken).AsTask(), AtOnce, "WriteAsync after DisposeAsync", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(harness.Capabilities.IsWriteAfterCloseFailure(failure), $"WriteAsync after DisposeAsync failed with {failure.GetType().Name}, which is not the failure this implementation documents.");
	}

	// Disposes the transport and asserts that the dispose returns within a bound and does not throw.
	private static async Task DisposeWithinAsync(ITransportContractSession session, TimeSpan bound, string subject, CancellationToken cancellationToken) =>
		await ContractCheck.DoesNotThrowAsync(() => ContractCheck.CompletesWithinAsync(session.Transport.DisposeAsync().AsTask(), bound, subject, cancellationToken), subject).ConfigureAwait(false);

	// Waits for a task that may end in any way (completed, cancelled, faulted) without letting its exception escape: the scenario only asks whether it ended.
	private static async Task Settle(Task task)
	{
		try
		{
			await task.ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not ContractViolationException)
		{
			_ = ex;
		}
	}
}
