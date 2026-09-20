// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using static GoldBull.NetTiller.Testing.Contracts.TransportContractSupport;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class TransportContractScenarios
{
	private static async Task WaitForDataWithPendingDataReturnsTrueWithoutConsumingItAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.SendAsync("hello", cancellationToken).ConfigureAwait(false);
		bool first = await WaitForDataAsync(session, Arrival, cancellationToken).ConfigureAwait(false);
		bool again = await WaitForDataAsync(session, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, "hello".Length, "the pending text", cancellationToken).ConfigureAwait(false);
		bool afterRead = await WaitForDataAsync(session, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);

		ContractCheck.True(first, "WaitForDataAsync with text on its way: expected true.");
		ContractCheck.True(again, "WaitForDataAsync a second time, before the text was read: expected true (waiting does not consume).");
		ContractCheck.EqualText("hello", text, "the text read after the waits");
		ContractCheck.False(afterRead, "WaitForDataAsync after the text was read: expected false.");
	}

	private static async Task WaitForDataWithNoDataReturnsFalseAfterTheTimeoutAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		TimeSpan timeout = TimeSpan.FromMilliseconds(250);
		long clock = session.TimeProvider.GetTimestamp();
		long wall = Stopwatch.GetTimestamp();

		bool result = await WaitForDataAsync(session, timeout, cancellationToken).ConfigureAwait(false);
		TimeSpan elapsed = session.TimeProvider.GetElapsedTime(clock);
		TimeSpan elapsedWall = Stopwatch.GetElapsedTime(wall);

		ContractCheck.False(result, "WaitForDataAsync with no data: expected false once the timeout elapsed.");
		ContractCheck.True(elapsed >= timeout - TimeSpan.FromMilliseconds(50), $"WaitForDataAsync returned after {elapsed.TotalMilliseconds:0} ms on the clock of the transport, before the timeout of {timeout.TotalMilliseconds:0} ms.");
		ContractCheck.Within(elapsedWall, timeout + Release, "WaitForDataAsync with a timeout of 250 ms");
		ContractCheck.True(session.Transport.IsAlive, "IsAlive after a wait that timed out: expected true.");

		await session.Peer.SendAsync("after", cancellationToken).ConfigureAwait(false);
		ContractCheck.EqualText("after", await ReadAtLeastAsync(session, "after".Length, "the text sent after the timed-out wait", cancellationToken).ConfigureAwait(false), "the text sent after the timed-out wait");
	}

	private static async Task WaitForDataWithZeroTimeoutReturnsAtOnceAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		long wall = Stopwatch.GetTimestamp();

		bool result = await WaitForDataAsync(session, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);

		ContractCheck.False(result, "WaitForDataAsync(TimeSpan.Zero) with no data: expected false.");
		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), AtOnce, "WaitForDataAsync(TimeSpan.Zero)");
	}

	private static async Task WaitForDataArrivingDuringTheWaitReturnsTrueAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		long clock = session.TimeProvider.GetTimestamp();

		await session.Peer.SendAfterAsync(TimeSpan.FromMilliseconds(200), "late", cancellationToken).ConfigureAwait(false);
		bool result = await WaitForDataAsync(session, Arrival, cancellationToken).ConfigureAwait(false);
		TimeSpan elapsed = session.TimeProvider.GetElapsedTime(clock);

		ContractCheck.True(result, "WaitForDataAsync with data arriving after 200 ms and a timeout of 30 s: expected true.");
		ContractCheck.True(elapsed < Arrival - TimeSpan.FromSeconds(1), $"WaitForDataAsync took {elapsed.TotalSeconds:0.0} s on the clock of the transport: it must return when the data arrives, not when the timeout elapses.");
		ContractCheck.EqualText("late", await ReadAtLeastAsync(session, "late".Length, "the late text", cancellationToken).ConfigureAwait(false), "the text that arrived during the wait");
	}

	private static async Task WaitForDataArrivingAfterTheTimeoutIsFoundByTheNextWaitAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.SendAfterAsync(TimeSpan.FromMilliseconds(1500), "later", cancellationToken).ConfigureAwait(false);
		bool early = await WaitForDataAsync(session, TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
		bool next = await WaitForDataAsync(session, Arrival, cancellationToken).ConfigureAwait(false);

		ContractCheck.False(early, "WaitForDataAsync with a timeout of 100 ms and data due after 1500 ms: expected false.");
		ContractCheck.True(next, "WaitForDataAsync after a wait that timed out, with the data due now: expected true (a timed-out wait loses nothing).");
		ContractCheck.EqualText("later", await ReadAtLeastAsync(session, "later".Length, "the text that arrived after the timeout", cancellationToken).ConfigureAwait(false), "the text that arrived after the timed-out wait");
	}

	private static async Task WaitForDataWithACancelledTokenThrowsAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(() => session.Transport.WaitForDataAsync(Arrival, cancelled.Token).AsTask(), AtOnce, "WaitForDataAsync with a cancelled token", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(session.Transport.IsAlive, "IsAlive after a cancelled wait: expected true.");
	}

	private static async Task WaitForDataCancelledWhileWaitingReturnsWithinOneSecondAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.WaitsInRealTime, "The transport does not wait in real time: a wait returns before it can be cancelled.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(150));
		long wall = Stopwatch.GetTimestamp();

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(
			() => session.Transport.WaitForDataAsync(Forever, cancel.Token).AsTask(),
			TimeSpan.FromMilliseconds(150) + AtOnce,
			"WaitForDataAsync cancelled after 150 ms (the cancellation must be observed within one second)",
			cancellationToken).ConfigureAwait(false);

		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), TimeSpan.FromMilliseconds(150) + AtOnce, "WaitForDataAsync cancelled after 150 ms");
		ContractCheck.True(session.Transport.IsAlive, "IsAlive after a cancelled wait: expected true (cancelling a wait does not close the transport).");
		await session.Peer.SendAsync("still here", cancellationToken).ConfigureAwait(false);
		ContractCheck.EqualText("still here", await ReadAtLeastAsync(session, "still here".Length, "the text sent after the cancelled wait", cancellationToken).ConfigureAwait(false), "the text sent after the cancelled wait");
	}
}
