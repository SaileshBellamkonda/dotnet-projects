// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the sink that writes the hash-chained audit, without the client: what a record is chained from, that the sink appends and flushes before it returns, what it does on the event of a start and on every other event when the destination fails, is
/// full, is slow or cannot be opened, that it never does its input and output on the thread of its caller, that its calls are serialized into one chain, that a chain continues from the head a host hands over, and that it disposes what it opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it; the tests dispose the sink.")]
public sealed class HashChainedAuditSinkTests
{
	private static readonly AuditEvent _started = Baseline with { Outcome = AuditOutcome.Started };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static HashChainedAuditSink SinkOver(ScriptedStream destination, int maxPendingRecords = 1024, AuditChainHead? continueFrom = null) => new(() => destination, continueFrom ?? AuditChainHead.Genesis, maxPendingRecords);

	/// <summary>
	/// Verifies that the first event is written as the first record of a chain (index 0, the hash of the genesis before it, the hash of the independent vector), flushed once, and that the head and the status move on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_TheFirstEvent_WritesTheFirstRecordFlushesAndMovesTheHead()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);

		// Act
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		string line = Assert.Single(Lines(destination));
		Assert.Equal("0", ValueOf(line, "index"));
		Assert.Equal(GENESIS, ValueOf(line, "previousHash"));
		Assert.Equal("ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2", ValueOf(line, "hash"));
		Assert.EndsWith("\n", Text(destination), StringComparison.Ordinal);
		Assert.Equal(1, destination.WriteCalls);
		Assert.Equal(1, destination.FlushCalls);
		Assert.Equal(new AuditChainHead(1, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2"), sink.Head);
		Assert.False(sink.IsFaulted);
		Assert.Equal(0, sink.DroppedRecords);
		Assert.Equal(0, sink.PendingRecords);
	}

	/// <summary>
	/// Verifies that the chain is numbered by the sink and not by the events: events whose sequence numbers are out of order and have gaps give the indexes 0 to 4 in the order they were written, each record names the hash of the one before it, one write and
	/// one flush are made for each record, the sequence number of an event stays a hashed member of its record, and the chain verifies with the head the sink reports.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ManyEvents_NumbersTheChainItselfAndChainsEachRecordFromTheOneBefore()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);

		// Act
		foreach (AuditEvent auditEvent in FiveEvents())
		{
			await sink.WriteAsync(auditEvent, Ct);
		}

		string[] lines = Lines(destination);
		AuditChainVerification verification = AuditChainVerifier.Verify(lines);

		// Assert
		Assert.Equal(["0", "1", "2", "3", "4"], lines.Select(static line => ValueOf(line, "index")));
		Assert.Equal(["7", "3", "9", "12", "99"], lines.Select(static line => ValueOf(line, "sequence")));
		Assert.Equal(GENESIS, ValueOf(lines[0], "previousHash"));
		for (int index = 1; index < lines.Length; index++)
		{
			Assert.Equal(ValueOf(lines[index - 1], "hash"), ValueOf(lines[index], "previousHash"));
		}

		Assert.Equal(5, destination.WriteCalls);
		Assert.Equal(5, destination.FlushCalls);
		Assert.True(verification.IsValid);
		Assert.Equal(verification.Head, sink.Head);
	}

	/// <summary>
	/// Verifies that the dry-run marker, a denial and its reason code, and the other members of an event reach the record, so that what the chain protects is what happened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AnEventOfADryRunAndADenial_WritesTheMarkerAndTheReason()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);

		// Act
		await sink.WriteAsync(Baseline with { IsDryRun = true, Outcome = AuditOutcome.Denied, ReasonCode = "policy.blocked", Actor = null }, Ct);
		string line = Assert.Single(Lines(destination));

		// Assert
		Assert.Equal("true", ValueOf(line, "isDryRun"));
		Assert.Equal("Denied", ValueOf(line, "outcome"));
		Assert.Equal("policy.blocked", ValueOf(line, "reasonCode"));
		Assert.Equal("null", ValueOf(line, "actor"));
	}

	/// <summary>
	/// Verifies that a call returns its task before any input or output is done: the call comes back while the factory of the destination is still blocked. The bound that the client puts on a sink counts from the moment the sink has returned its task, so
	/// a sink that did its input and output on the thread of its caller could not be refused at the bound when the destination hangs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheDestinationBlocksWhileItIsOpened_StillReturnsItsTaskAtOnce()
	{
		// Arrange
		using ManualResetEventSlim entered = new();
		using ManualResetEventSlim release = new();
		using ManualResetEventSlim returned = new();
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = new(
			() =>
			{
				entered.Set();
				_ = release.Wait(TimeSpan.FromSeconds(30), Ct);
				return destination;
			},
			AuditChainHead.Genesis,
			maxPendingRecords: 8);
		ValueTask write = default;
		Thread caller = new(() =>
		{
			write = sink.WriteAsync(Baseline, CancellationToken.None);
			returned.Set();
		});

		// Act
		caller.Start();
		bool returnedAtOnce = returned.Wait(TimeSpan.FromSeconds(10), Ct);
		release.Set();
		caller.Join(TimeSpan.FromSeconds(30));
		await write.AsTask().WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.True(returnedAtOnce, "The call did not return its task while the destination was being opened.");
		Assert.True(entered.IsSet);
		Assert.Single(Lines(destination));
	}

	/// <summary>
	/// Verifies that the destination is opened by the first write and not before: not when the sink is made, and once however many records follow.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_OpensTheDestinationAtTheFirstWriteOnly()
	{
		// Arrange
		int opened = 0;
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = new(() =>
		{
			_ = Interlocked.Increment(ref opened);
			return destination;
		}, AuditChainHead.Genesis, maxPendingRecords: 8);
		int beforeTheFirstWrite = opened;

		// Act
		await sink.WriteAsync(Baseline, Ct);
		await sink.WriteAsync(Baseline, Ct);
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal(0, beforeTheFirstWrite);
		Assert.Equal(1, opened);
		Assert.Equal(3, Lines(destination).Length);
	}

	/// <summary>
	/// Verifies that a destination that cannot be opened (the factory throws, returns nothing, or returns a stream that cannot be written) fails the write of every event, the event of a start and any other event alike, with the failure itself, all counted, that nothing is
	/// written, that a stream that cannot be written is disposed, and that the sink is not faulted: the next write opens the destination again and, when it can, writes the first record.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheDestinationCannotBeOpened_FailsEveryEventAndTriesAgainAtTheNextWrite()
	{
		// Arrange
		ScriptedStream good = new();
		using MemoryStream readOnly = new([], writable: false);
		int calls = 0;
		await using HashChainedAuditSink sink = new(
			() => Interlocked.Increment(ref calls) switch
			{
				1 => throw new IOException("the share is gone"),
				2 => null!,
				3 => readOnly,
				_ => good,
			},
			AuditChainHead.Genesis,
			maxPendingRecords: 8);

		// Act
		IOException thrown = await Assert.ThrowsAsync<IOException>(async () => await sink.WriteAsync(Baseline, Ct));
		Exception? nothing = await Record.ExceptionAsync(async () => await sink.WriteAsync(_started, Ct));
		Exception? notWritable = await Record.ExceptionAsync(async () => await sink.WriteAsync(Baseline, Ct));
		await sink.WriteAsync(Baseline, Ct);
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal("the share is gone", thrown.Message);
		Assert.IsType<InvalidOperationException>(nothing);
		Assert.IsType<InvalidOperationException>(notWritable);
		Assert.Equal("The destination of the audit chain was not opened.", nothing.Message);
		Assert.Equal("The destination of the audit chain cannot be written.", notWritable.Message);
		Assert.False(readOnly.CanRead);
		Assert.Equal(4, calls);
		Assert.Equal(3, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Equal(2, sink.Head.Count);
		Assert.Equal(2, Lines(good).Length);
	}

	/// <summary>
	/// Verifies that a destination that cannot be opened fails an event that is not a start too, with the failure itself and not quietly: the core logs the failure of a sink once for each event, and that log line is how a host that fails open learns that its audit is not
	/// written. The event is counted and nothing is written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheDestinationCannotBeOpened_FailsAnEventThatIsNotAStartToo()
	{
		// Arrange
		await using HashChainedAuditSink sink = new(() => throw new IOException("the share is gone"), AuditChainHead.Genesis, maxPendingRecords: 8);

		// Act
		IOException thrown = await Assert.ThrowsAsync<IOException>(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.Equal("the share is gone", thrown.Message);
		Assert.Equal(1, sink.DroppedRecords);
		Assert.Equal(AuditChainHead.Genesis, sink.Head);
	}

	/// <summary>
	/// Verifies that a write that fails once bytes may have reached the destination faults the sink: the failure reaches the caller whatever the event, the head does not move, and every write after it is refused with the same text, the event of a start and any other event
	/// alike, counted, without touching the destination again, because a half line would break the chain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenAWriteFails_FaultsTheSinkAndRefusesEveryWriteAfterIt()
	{
		// Arrange
		ScriptedStream destination = new() { Failure = static number => number == 2 ? new IOException("disk full") : null };
		await using HashChainedAuditSink sink = SinkOver(destination);
		await sink.WriteAsync(Baseline, Ct);

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(async () => await sink.WriteAsync(_started, Ct));
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(_started, Ct));
		InvalidOperationException alsoRefused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.Equal("disk full", failure.Message);
		Assert.Equal("The audit chain stopped after a write failed; nothing more is written until the container is started again.", refused.Message);
		Assert.Equal(refused.Message, alsoRefused.Message);
		Assert.True(sink.IsFaulted);
		Assert.Equal(3, sink.DroppedRecords);
		Assert.Equal(1, sink.Head.Count);
		Assert.Equal(2, destination.WriteCalls);
		Assert.Single(Lines(destination));
	}

	/// <summary>
	/// Verifies that a write that fails on an event that is not a start fails the call with the failure, is counted, and faults the sink all the same.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenAWriteFailsOnAnEventThatIsNotAStart_FailsItAndFaultsTheSink()
	{
		// Arrange
		ScriptedStream destination = new() { Failure = static _ => new IOException("disk full") };
		await using HashChainedAuditSink sink = SinkOver(destination);

		// Act
		IOException thrown = await Assert.ThrowsAsync<IOException>(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.Equal("disk full", thrown.Message);
		Assert.True(sink.IsFaulted);
		Assert.Equal(1, sink.DroppedRecords);
		Assert.Equal(AuditChainHead.Genesis, sink.Head);
	}

	/// <summary>
	/// Verifies that a flush that fails faults the sink like a write that fails: the head stays where it was, the event of a start fails with the failure, and later writes are refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenAFlushFails_FaultsTheSinkAndLeavesTheHead()
	{
		// Arrange
		ScriptedStream destination = new() { FlushFailure = static _ => new IOException("cannot flush") };
		await using HashChainedAuditSink sink = SinkOver(destination);

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(async () => await sink.WriteAsync(_started, Ct));
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(_started, Ct));

		// Assert
		Assert.Equal("cannot flush", failure.Message);
		Assert.IsType<InvalidOperationException>(refused);
		Assert.True(sink.IsFaulted);
		Assert.Equal(AuditChainHead.Genesis, sink.Head);
		Assert.Equal(1, destination.WriteCalls);
	}

	/// <summary>
	/// Verifies that a record that cannot be made (a text that is not valid Unicode, or a record over the limit) is refused before anything is written, which is not a fault of the destination: a start fails, anything else is dropped, both counted, and the next
	/// event is written as the first record of the chain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheRecordCannotBeMade_RefusesItWithoutFaultingTheSink()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);
		AuditEvent oversized = _started with { Host = new string('h', 20_000) };
		AuditEvent broken = _started with { Host = "router-\uD800.example.net" };

		// Act
		Exception? tooLong = await Record.ExceptionAsync(async () => await sink.WriteAsync(oversized, Ct));
		Exception? notUnicode = await Record.ExceptionAsync(async () => await sink.WriteAsync(broken, Ct));
		Exception? dropped = await Record.ExceptionAsync(async () => await sink.WriteAsync(oversized with { Outcome = AuditOutcome.Succeeded }, Ct));
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.IsType<InvalidOperationException>(tooLong);
		Assert.NotNull(notUnicode);
		Assert.Null(dropped);
		Assert.Equal(3, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Equal(0, destination.FlushCalls - 1);
		string line = Assert.Single(Lines(destination));
		Assert.Equal("0", ValueOf(line, "index"));
	}

	/// <summary>
	/// Verifies that an event that is not a start and holds a text that is not valid Unicode (an unpaired surrogate in the host, as a device can send one) is dropped quietly and counted, and that the chain goes on: the next event is the first record, and the sink is not
	/// faulted. The same text in the event of a start fails the call, so that a domain that fails closed refuses the operation.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenAnEventThatIsNotAStartHoldsATextThatIsNotUnicode_DropsItQuietlyAndTheChainGoesOn()
	{
		// Arrange
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = SinkOver(destination);
		AuditEvent broken = Baseline with { Host = "router-\uD800.example.net" };

		// Act
		Exception? dropped = await Record.ExceptionAsync(async () => await sink.WriteAsync(broken, Ct));
		Exception? refused = await Record.ExceptionAsync(async () => await sink.WriteAsync(broken with { Outcome = AuditOutcome.Started }, Ct));
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Null(dropped);
		Assert.IsAssignableFrom<EncoderFallbackException>(refused);
		Assert.Equal(2, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Equal("0", ValueOf(Assert.Single(Lines(destination)), "index"));
	}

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

	/// <summary>
	/// Verifies that the sink disposes the destination it opened, once, however often it is disposed, in either way, and that a sink that never wrote never opened it; and that a write after the disposal fails a start with an object-disposed exception and drops
	/// any other event, counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test exercises the synchronous disposal that the container calls.")]
	public async Task Dispose_DisposesTheDestinationOnceAndRefusesWritesAfterIt()
	{
		// Arrange
		ScriptedStream opened = new();
		int opens = 0;
		HashChainedAuditSink sink = new(() =>
		{
			_ = Interlocked.Increment(ref opens);
			return opened;
		}, AuditChainHead.Genesis, maxPendingRecords: 8);
		await sink.WriteAsync(Baseline, Ct);
		int never = 0;
		HashChainedAuditSink unused = new(() =>
		{
			_ = Interlocked.Increment(ref never);
			return new ScriptedStream();
		}, AuditChainHead.Genesis, maxPendingRecords: 8);

		// Act
		sink.Dispose();
		await sink.DisposeAsync();
		sink.Dispose();
		await unused.DisposeAsync();
		Exception? started = await Record.ExceptionAsync(async () => await sink.WriteAsync(_started, Ct));
		Exception? other = await Record.ExceptionAsync(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.Equal(1, opened.Disposals);
		Assert.Equal(1, opens);
		Assert.Equal(0, never);
		Assert.IsType<ObjectDisposedException>(started);
		Assert.Null(other);
		Assert.Equal(2, sink.DroppedRecords);
		Assert.Single(Lines(opened));
	}

	/// <summary>
	/// Verifies that each way of disposing the sink, on its own (the synchronous one, which the container calls, and the asynchronous one), refuses the writes after it: a start fails with an object-disposed exception, any other event is dropped and counted, and
	/// the destination of a sink that never wrote is not opened by them.
	/// </summary>
	/// <param name="asynchronous">Whether the sink is disposed with the asynchronous disposal.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test exercises the synchronous disposal that the container calls.")]
	public async Task Dispose_InEitherWayOnItsOwn_RefusesWritesAfterIt(bool asynchronous)
	{
		// Arrange
		int opens = 0;
		HashChainedAuditSink sink = new(() =>
		{
			_ = Interlocked.Increment(ref opens);
			return new ScriptedStream();
		}, AuditChainHead.Genesis, maxPendingRecords: 8);

		// Act
		if (asynchronous)
		{
			await sink.DisposeAsync();
		}
		else
		{
			sink.Dispose();
		}

		Exception? started = await Record.ExceptionAsync(async () => await sink.WriteAsync(_started, Ct));
		Exception? other = await Record.ExceptionAsync(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.IsType<ObjectDisposedException>(started);
		Assert.Null(other);
		Assert.Equal(0, opens);
		Assert.Equal(2, sink.DroppedRecords);
	}

	/// <summary>
	/// Verifies that the sink refuses what it cannot work with: a missing event, a missing factory or head, and a limit below one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sink_WithoutItsParts_Throws()
	{
		// Arrange
		await using HashChainedAuditSink sink = SinkOver(new ScriptedStream());
		Func<Stream>? noFactory = null;
		AuditChainHead? noHead = null;

		// Act
		ArgumentNullException noEvent = await Assert.ThrowsAsync<ArgumentNullException>(async () => await sink.WriteAsync(null!, Ct));
		ArgumentNullException factory = Assert.Throws<ArgumentNullException>(() => new HashChainedAuditSink(noFactory!, AuditChainHead.Genesis, maxPendingRecords: 1));
		ArgumentNullException head = Assert.Throws<ArgumentNullException>(() => new HashChainedAuditSink(() => new MemoryStream(), noHead!, maxPendingRecords: 1));
		ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(() => new HashChainedAuditSink(() => new MemoryStream(), AuditChainHead.Genesis, maxPendingRecords: 0));
		ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(() => new HashChainedAuditSink(() => new MemoryStream(), AuditChainHead.Genesis, maxPendingRecords: -1));

		// Assert
		Assert.Equal("auditEvent", noEvent.ParamName);
		Assert.Equal("destination", factory.ParamName);
		Assert.Equal("continueFrom", head.ParamName);
		Assert.Equal("maxPendingRecords", zero.ParamName);
		Assert.Equal("maxPendingRecords", negative.ParamName);
	}

	/// <summary>
	/// Verifies the status of a sink that was made and not used: the head it was given, nothing dropped, nothing pending, not faulted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test reads the sink through the interface that the host gets from the container.")]
	public async Task Status_OfASinkThatWasNotUsed_IsTheHeadItWasGivenAndNothingElse()
	{
		// Arrange
		AuditChainHead given = new(7, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2");
		await using HashChainedAuditSink sink = SinkOver(new ScriptedStream(), continueFrom: given);

		// Act
		IAuditChainStatus status = sink;

		// Assert
		Assert.Equal(given, status.Head);
		Assert.Equal(0, status.DroppedRecords);
		Assert.Equal(0, status.PendingRecords);
		Assert.False(status.IsFaulted);
	}
}
