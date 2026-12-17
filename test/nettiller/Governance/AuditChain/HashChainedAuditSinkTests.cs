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
public sealed partial class HashChainedAuditSinkTests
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
