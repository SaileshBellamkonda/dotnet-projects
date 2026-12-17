// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class HashChainedAuditSinkTests
{
	/// <summary>
	/// Verifies what happens when the pending records fill the limit: with a limit of one and a write that is held in the destination, the event of a start is refused at once with an exception, any other event is dropped at once, both counted, and neither waits
	/// for the held write. When the destination lets go the held record is written, and a later event finds a free place.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenThePendingRecordsFillTheLimit_RefusesAStartAndDropsAnythingElseAtOnce()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		await using HashChainedAuditSink sink = SinkOver(destination, maxPendingRecords: 1);
		Task held = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(_started, Ct));
		Exception? dropped = await Record.ExceptionAsync(async () => await sink.WriteAsync(Baseline, Ct));
		int pendingWhileHeld = sink.PendingRecords;
		_ = hold.TrySetResult();
		await held.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal("The audit chain is full: its pending records are at the limit.", refused.Message);
		Assert.Null(dropped);
		Assert.Equal(1, pendingWhileHeld);
		Assert.Equal(2, sink.DroppedRecords);
		Assert.Equal(2, sink.Head.Count);
		Assert.Equal(2, Lines(destination).Length);
		Assert.True(AuditChainVerifier.Verify(Lines(destination)).IsValid);
		Assert.Equal(0, sink.PendingRecords);
	}

	/// <summary>
	/// Verifies the edge of the limit: with a limit of two, a second record waits behind the one that is being written and a third is refused, and the two that were accepted are written in order when the destination lets go.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithALimitOfTwo_AcceptsASecondRecordAndRefusesAThird()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		await using HashChainedAuditSink sink = SinkOver(destination, maxPendingRecords: 2);
		Task first = sink.WriteAsync(Baseline with { Sequence = 1 }, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Task second = sink.WriteAsync(Baseline with { Sequence = 2 }, Ct).AsTask();
		await UntilAsync(() => sink.PendingRecords == 2);

		// Act
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(_started, Ct));
		_ = hold.TrySetResult();
		await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.IsType<InvalidOperationException>(refused);
		Assert.Equal(1, sink.DroppedRecords);
		Assert.Equal(["1", "2"], Lines(destination).Select(static line => ValueOf(line, "sequence")));
		Assert.True(AuditChainVerifier.Verify(Lines(destination)).IsValid);
	}

	/// <summary>
	/// Verifies that a call that waits for the chain gives up when its token is canceled: every event, the event of a start and any other, fails with the cancellation, as a sink that honours its token does, both are counted, and the record that is being written is not hurt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheTokenIsCanceledWhileItWaits_GivesUpAndCountsTheEvent()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		await using HashChainedAuditSink sink = SinkOver(destination, maxPendingRecords: 3);
		Task held = sink.WriteAsync(Baseline, Ct).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		using CancellationTokenSource giveUp = new();
		Task waitingStart = sink.WriteAsync(_started, giveUp.Token).AsTask();
		Task waitingOther = sink.WriteAsync(Baseline, giveUp.Token).AsTask();
		await UntilAsync(() => sink.PendingRecords == 3);

		// Act
		await giveUp.CancelAsync();
		Exception? start = await Record.ExceptionAsync(() => waitingStart.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		Exception? other = await Record.ExceptionAsync(() => waitingOther.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		_ = hold.TrySetResult();
		await held.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(start);
		Assert.IsAssignableFrom<OperationCanceledException>(other);
		Assert.Equal(2, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Single(Lines(destination));
		Assert.Equal(0, sink.PendingRecords);
	}

	/// <summary>
	/// Verifies that the token of the caller does not reach the destination: a call whose token is canceled while its record is being written still writes the whole record, so a cancellation never leaves half a line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheTokenIsCanceledDuringTheWrite_StillWritesTheWholeRecord()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		await using HashChainedAuditSink sink = SinkOver(destination);
		using CancellationTokenSource giveUp = new();
		Task write = sink.WriteAsync(Baseline, giveUp.Token).AsTask();
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		await giveUp.CancelAsync();
		_ = hold.TrySetResult();
		await write.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		string line = Assert.Single(Lines(destination));
		Assert.Equal("ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2", ValueOf(line, "hash"));
		Assert.Equal(0, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
	}

	/// <summary>
	/// Verifies that parallel writers make one chain: many calls at once give records that are numbered one after the other with no gap and no repeat, that each name the hash of the one before, and the chain verifies; every event is in it once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_FromManyThreadsAtOnce_MakesOneChainWithoutAGapOrARepeat()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);
		long[] sequences = [.. Enumerable.Range(1, 256).Select(static number => (long)number)];

		// Act
		await Task.WhenAll(sequences.Select(sequence => Task.Run(async () => await sink.WriteAsync(Baseline with { Sequence = sequence }, Ct), Ct)));
		string[] lines = Lines(destination);
		AuditChainVerification verification = AuditChainVerifier.Verify(lines);

		// Assert
		Assert.Equal(256, lines.Length);
		Assert.True(verification.IsValid);
		Assert.Equal(256, verification.Head.Count);
		Assert.Equal(sequences, lines.Select(static line => long.Parse(ValueOf(line, "sequence"), CultureInfo.InvariantCulture)).Order());
		Assert.Equal(Enumerable.Range(0, 256).Select(static number => number.ToString(CultureInfo.InvariantCulture)), lines.Select(static line => ValueOf(line, "index")));
		Assert.Equal(0, sink.DroppedRecords);
		Assert.Equal(256, destination.FlushCalls);
		Assert.Equal(verification.Head, sink.Head);
	}

	/// <summary>
	/// Verifies the accounting under a small limit with a destination that holds its writes: of 200 events that arrive at once with a limit of four, exactly four take a place and the other 196 are dropped at once and counted, whichever events they are; when the destination lets
	/// go, the four that were accepted are written, and what was written verifies.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_FromManyThreadsAtOnceWithASmallLimit_AcceptsExactlyTheLimitAndCountsTheRest()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		await using HashChainedAuditSink sink = SinkOver(destination, maxPendingRecords: 4);

		// Act
		Task[] writes = [.. Enumerable.Range(1, 200).Select(number => Task.Run(async () => await sink.WriteAsync(Baseline with { Sequence = number }, Ct), Ct))];
		await UntilAsync(() => sink.DroppedRecords == 196);
		int pendingWhileHeld = sink.PendingRecords;
		_ = hold.TrySetResult();
		await Task.WhenAll(writes).WaitAsync(TimeSpan.FromSeconds(30), Ct);
		string[] lines = Lines(destination);

		// Assert
		Assert.Equal(4, pendingWhileHeld);
		Assert.Equal(4, lines.Length);
		Assert.Equal(196, sink.DroppedRecords);
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
		Assert.Equal(4, sink.Head.Count);
		Assert.Equal(0, sink.PendingRecords);
	}

	/// <summary>
	/// Verifies that a chain continues from the head of the chain that is already in the destination: the next record has the index that is the count and follows the hash, and the whole destination verifies.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AfterAnotherSink_ContinuesTheChainFromTheHeadItWasGiven()
	{
		// Arrange
		ScriptedStream destination = new();
		await using (HashChainedAuditSink first = SinkOver(destination))
		{
			await first.WriteAsync(Baseline, Ct);
			await first.WriteAsync(Baseline, Ct);
			await first.WriteAsync(Baseline, Ct);
		}

		AuditChainHead head = AuditChainVerifier.Verify(Lines(destination)).Head;
		ScriptedStream appended = new();
		appended.Write(destination.ToArray());
		await using HashChainedAuditSink second = SinkOver(appended, continueFrom: head);

		// Act
		await second.WriteAsync(Baseline, Ct);
		await second.WriteAsync(Baseline, Ct);
		string[] lines = Lines(appended);

		// Assert
		Assert.Equal(3, head.Count);
		Assert.Equal(head, new AuditChainHead(3, ValueOf(lines[2], "hash")));
		Assert.Equal(["0", "1", "2", "3", "4"], lines.Select(static line => ValueOf(line, "index")));
		Assert.Equal(head.Hash, ValueOf(lines[3], "previousHash"));
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
		Assert.Equal(5, second.Head.Count);
	}
}
