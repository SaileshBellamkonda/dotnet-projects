// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class HashChainedAuditSinkTests
{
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
}
