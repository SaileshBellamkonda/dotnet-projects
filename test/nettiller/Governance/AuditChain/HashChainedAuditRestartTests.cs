// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of what happens to a destination across a restart (the sinks write through a stream that the sink may dispose and that does not close the memory behind it, which the test goes on to read and cut): a record that was cut off by a failure and what a host does about it (cut the destination to the length that verified and continue from the head), the two ways in which a host can corrupt a chain
/// (continue without cutting, or without the head), and the refusal of a destination that already holds data when the chain starts at the genesis.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it; the tests dispose the sink.")]
public sealed class HashChainedAuditRestartTests
{
	private const string HOLDS_DATA = "The destination of the audit chain already holds data, and the chain starts at the genesis: continue the chain from its head, or use an empty destination.";

	private const string NOT_POSITIONED = "The destination of the audit chain cannot be measured or positioned at its end.";

	private static readonly AuditEvent _started = Baseline with { Outcome = AuditOutcome.Started };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static HashChainedAuditSink SinkOver(Stream destination, AuditChainHead? continueFrom = null) => new(() => destination, continueFrom ?? AuditChainHead.Genesis, maxPendingRecords: 8);

	private static async Task<AuditChainVerification> VerifyAsync(MemoryStream destination)
	{
		using MemoryStream copy = new(destination.ToArray());
		return await AuditChainVerifier.VerifyAsync(copy, Ct);
	}

	/// <summary>
	/// Verifies the restart that the documentation tells a host to make after a write that was cut off: three records are written, the fourth write puts some of its bytes into the destination and fails, the chain stops; the verifier reports the torn line (not well formed, at the
	/// fourth place) with the length of the three records that verified; the host cuts the destination to that length and continues from the head, and the whole destination then verifies, with the records of the new run after the three.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Restart_AfterARecordThatWasCutOff_CutsTheDestinationToTheVerifiedLengthAndContinuesFromTheHead()
	{
		// Arrange
		ScriptedStream destination = new() { Tear = static number => number == 4 ? 60 : null };
		await using (HashChainedAuditSink first = SinkOver(new WriteOnlyStream(destination)))
		{
			for (int number = 1; number <= 3; number++)
			{
				await first.WriteAsync(Baseline with { Sequence = number }, Ct);
			}

			IOException failure = await Assert.ThrowsAsync<IOException>(async () => await first.WriteAsync(_started, Ct));
			Assert.Equal("the write was cut off", failure.Message);
			Assert.True(first.IsFaulted);
			Assert.Equal(3, first.Head.Count);
		}

		// Act
		AuditChainVerification torn = await VerifyAsync(destination);
		destination.SetLength(torn.ValidByteLength);
		destination.Position = destination.Length;
		await using (HashChainedAuditSink second = SinkOver(new WriteOnlyStream(destination), torn.Head))
		{
			await second.WriteAsync(Baseline with { Sequence = 4 }, Ct);
			await second.WriteAsync(Baseline with { Sequence = 5 }, Ct);
		}

		AuditChainVerification again = await VerifyAsync(destination);

		// Assert
		Assert.False(torn.IsValid);
		Assert.Equal(AuditChainFailure.Malformed, torn.Failure);
		Assert.Equal(3, torn.FirstBadIndex);
		Assert.Equal(3, torn.Head.Count);
		Assert.True(again.IsValid);
		Assert.Equal(5, again.Head.Count);
		Assert.Equal(["1", "2", "3", "4", "5"], Lines(destination).Select(static line => ValueOf(line, "sequence")));
	}

	/// <summary>
	/// Verifies the harm that the cut is for: when a host continues from the head without cutting the destination, the next record is written onto the bytes of the torn line, so that line stays one line that is not well formed, and the chain verifies no further than the three
	/// records before it. Nothing is forged, but the new records cannot be verified: the evidence is lost until the host cuts and starts again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Restart_WithoutCuttingTheTornLine_GluesTheNextRecordOntoItAndTheChainStopsVerifyingThere()
	{
		// Arrange
		ScriptedStream destination = new() { Tear = static number => number == 4 ? 60 : null };
		AuditChainHead head;
		await using (HashChainedAuditSink first = SinkOver(new WriteOnlyStream(destination)))
		{
			for (int number = 1; number <= 3; number++)
			{
				await first.WriteAsync(Baseline with { Sequence = number }, Ct);
			}

			_ = await Assert.ThrowsAsync<IOException>(async () => await first.WriteAsync(_started, Ct));
			head = first.Head;
		}

		destination.Position = destination.Length;
		await using (HashChainedAuditSink second = SinkOver(new WriteOnlyStream(destination), head))
		{
			await second.WriteAsync(Baseline with { Sequence = 4 }, Ct);
		}

		// Act
		AuditChainVerification result = await VerifyAsync(destination);

		// Assert
		Assert.False(result.IsValid);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(3, result.FirstBadIndex);
		Assert.Equal(4, Lines(destination).Length);
	}

	/// <summary>
	/// Verifies the tear that the verifier cannot see: a last record that lost only its line feed verifies, with a length that has no line feed in it, and a record that is appended after it by a host that continues from the head is written onto the end of that line, so
	/// that the line stops being a record: a host has to check that the destination ends with a line feed before it continues.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Restart_AfterARecordThatLostOnlyItsLineFeed_VerifiesAndTheNextRecordIsGluedOntoIt()
	{
		// Arrange
		ScriptedStream written = new();
		await using (HashChainedAuditSink first = SinkOver(new WriteOnlyStream(written)))
		{
			for (int number = 1; number <= 3; number++)
			{
				await first.WriteAsync(Baseline with { Sequence = number }, Ct);
			}
		}

		byte[] withoutTheLastLineFeed = written.ToArray()[..^1];
		ScriptedStream destination = new();
		destination.Write(withoutTheLastLineFeed);

		// Act
		AuditChainVerification before = await VerifyAsync(destination);
		await using (HashChainedAuditSink second = SinkOver(new WriteOnlyStream(destination), before.Head))
		{
			await second.WriteAsync(Baseline with { Sequence = 4 }, Ct);
		}

		AuditChainVerification after = await VerifyAsync(destination);

		// Assert
		Assert.True(before.IsValid);
		Assert.Equal(3, before.Head.Count);
		Assert.Equal(withoutTheLastLineFeed.Length, before.ValidByteLength);
		Assert.False(after.IsValid);
		Assert.Equal(2, after.FirstBadIndex);
	}

	/// <summary>
	/// Verifies that a host that continues a chain without the head, in a destination that holds records and can be sought, is refused: the destination is not written (not one byte, and the factory is asked again at the next write), the failure is the fixed text that
	/// quotes nothing, the destination that was refused is disposed, the chain is not faulted and the event is counted, whatever the event: the start of an operation and any other event fail alike.
	/// </summary>
	/// <param name="outcome">The outcome of the event.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(AuditOutcome.Started)]
	[InlineData(AuditOutcome.Succeeded)]
	public async Task WriteAsync_ToADestinationThatHoldsDataWhenTheChainStartsAtTheGenesis_RefusesTheDestinationAndWritesNothing(AuditOutcome outcome)
	{
		// Arrange
		string[] earlier = await ChainOfAsync([Baseline, Baseline]);
		byte[] content = Encoding.UTF8.GetBytes(string.Concat(earlier.Select(static line => line + "\n")));
		ScriptedStream holding = new();
		holding.Write(content);
		ScriptedStream empty = new();
		int calls = 0;
		await using HashChainedAuditSink sink = new(() => Interlocked.Increment(ref calls) == 1 ? holding : empty, AuditChainHead.Genesis, maxPendingRecords: 8);

		// Act
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(Baseline with { Outcome = outcome }, Ct));
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal(HOLDS_DATA, refused.Message);
		Assert.Equal(content, holding.ToArray());
		Assert.Equal(0, holding.WriteCalls);
		Assert.Equal(1, holding.Disposals);
		Assert.Equal(2, calls);
		Assert.Equal(1, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Equal(1, sink.Head.Count);
		Assert.Single(Lines(empty));
	}

	/// <summary>
	/// Verifies that the refusal is for the genesis only: a destination that holds records is written when the chain continues from a head, and a destination that is empty is written when the chain starts at the genesis.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ToADestinationThatHoldsDataFromAHeadOrToAnEmptyOneAtTheGenesis_WritesTheRecord()
	{
		// Arrange
		string[] earlier = await ChainOfAsync([Baseline, Baseline]);
		ScriptedStream holding = new();
		holding.Write(Encoding.UTF8.GetBytes(string.Concat(earlier.Select(static line => line + "\n"))));
		ScriptedStream empty = new();
		await using HashChainedAuditSink continued = SinkOver(holding, AuditChainVerifier.Verify(earlier).Head);
		await using HashChainedAuditSink started = SinkOver(empty);

		// Act
		await continued.WriteAsync(Baseline, Ct);
		await started.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal(3, Lines(holding).Length);
		Assert.True(AuditChainVerifier.Verify(Lines(holding)).IsValid);
		Assert.Single(Lines(empty));
		Assert.Equal(0, continued.DroppedRecords);
		Assert.Equal(0, started.DroppedRecords);
	}

	/// <summary>
	/// Verifies that a destination that cannot be sought is written when the chain starts at the genesis, because its content cannot be known: the record is written to what arrives, and if the destination held records, the verifier reports the join at the first record of the new run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ToADestinationThatCannotBeSought_WritesTheRecordAndAJoinIsVisibleToTheVerifier()
	{
		// Arrange
		string[] earlier = await ChainOfAsync([Baseline, Baseline]);
		using MemoryStream arrived = new();
		await using HashChainedAuditSink sink = SinkOver(new WriteOnlyStream(arrived));

		// Act
		await sink.WriteAsync(Baseline, Ct);
		string[] joined = [.. earlier, .. Lines(arrived)];
		AuditChainVerification result = AuditChainVerifier.Verify(joined);

		// Assert
		Assert.Single(Lines(arrived));
		Assert.Equal(0, sink.DroppedRecords);
		Assert.False(result.IsValid);
		Assert.Equal(2, result.FirstBadIndex);
		Assert.Equal(AuditChainFailure.IndexMismatch, result.Failure);
	}

	/// <summary>
	/// Verifies that a chain that continues from a head writes at the end of a destination that can be sought, whatever the position of the stream: a stream that was opened without append stands at its start, and the first record that is continued would otherwise overwrite the start
	/// of the records that are there. Three records are written, a new stream is opened over the same bytes at position zero, the chain is continued from the head, and the fourth record follows the three: the bytes of the three are the same and the four records verify.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenContinuedOverADestinationThatStandsAtItsStart_AppendsAtTheEndAndKeepsTheRecordsThatAreThere()
	{
		// Arrange
		ScriptedStream written = new();
		await using (HashChainedAuditSink first = SinkOver(new WriteOnlyStream(written)))
		{
			for (int number = 1; number <= 3; number++)
			{
				await first.WriteAsync(Baseline with { Sequence = number }, Ct);
			}
		}

		byte[] three = written.ToArray();
		ScriptedStream reopened = new();
		reopened.Write(three);
		reopened.Position = 0;
		AuditChainVerification before = await VerifyAsync(reopened);
		await using HashChainedAuditSink second = SinkOver(reopened, before.Head);

		// Act
		await second.WriteAsync(Baseline with { Sequence = 4 }, Ct);
		AuditChainVerification after = await VerifyAsync(reopened);

		// Assert
		Assert.Equal(three, reopened.ToArray()[..three.Length]);
		Assert.True(after.IsValid);
		Assert.Equal(4, after.Head.Count);
		Assert.Equal(["1", "2", "3", "4"], Lines(reopened).Select(static line => ValueOf(line, "sequence")));
		Assert.Equal(0, second.DroppedRecords);
	}

	/// <summary>
	/// Verifies the same thing with real files, opened the three ways that a host may open one: a file that is opened to be written without append stands at its start, a file that is opened for append stands at its end, and the chain that continues from the head ends up
	/// with the new record after the records that were in the file, which verify.
	/// </summary>
	/// <param name="mode">How the file is opened.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(FileMode.Open)]
	[InlineData(FileMode.OpenOrCreate)]
	[InlineData(FileMode.Append)]
	public async Task WriteAsync_ToAFileThatIsOpenedInAnyMode_AppendsAtTheEndOfTheFile(FileMode mode)
	{
		// Arrange
		string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ndjson");
		string[] earlier = await ChainOfAsync([Baseline, Baseline, Baseline]);
		await File.WriteAllTextAsync(path, string.Concat(earlier.Select(static line => line + "\n")), Ct);
		try
		{
			await using (HashChainedAuditSink sink = new(() => new FileStream(path, mode, FileAccess.Write, FileShare.Read), AuditChainVerifier.Verify(earlier).Head, maxPendingRecords: 8))
			{
				await sink.WriteAsync(Baseline, Ct);
			}

			// Act
			await using FileStream read = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			AuditChainVerification result = await AuditChainVerifier.VerifyAsync(read, Ct);

			// Assert
			Assert.True(result.IsValid);
			Assert.Equal(4, result.Head.Count);
		}
		finally
		{
			File.Delete(path);
		}
	}

	/// <summary>
	/// Verifies that the refusal at the genesis looks at what the destination holds and not at where the stream stands: a destination that holds records and stands at its start is refused as one that stands at its end is, and nothing is written to it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ToADestinationThatHoldsDataAndStandsAtItsStartWhenTheChainStartsAtTheGenesis_IsRefusedToo()
	{
		// Arrange
		string[] earlier = await ChainOfAsync([Baseline, Baseline]);
		byte[] content = Encoding.UTF8.GetBytes(string.Concat(earlier.Select(static line => line + "\n")));
		ScriptedStream holding = new();
		holding.Write(content);
		holding.Position = 0;
		await using HashChainedAuditSink sink = SinkOver(holding);

		// Act
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(Baseline, Ct));

		// Assert
		Assert.Equal(HOLDS_DATA, refused.Message);
		Assert.Equal(content, holding.ToArray());
		Assert.Equal(0, holding.WriteCalls);
		Assert.Equal(1, holding.Disposals);
	}

	/// <summary>
	/// Verifies that a destination whose length cannot be read or that cannot be moved to its end is an open that failed, for every event, with a fixed text that holds nothing that the stream said (the message of such a failure can hold a path) and no inner exception: the
	/// stream is disposed each time (a stream that is not disposed is a handle that every retry leaks), the failure is counted, the chain is not faulted, and the next write opens the destination again.
	/// </summary>
	/// <param name="lengthFails">Whether the length cannot be read (otherwise the seek fails).</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WriteAsync_WhenTheDestinationCannotBeMeasuredOrMovedToItsEnd_FailsEveryEventWithAFixedTextDisposesItAndOpensItAgain(bool lengthFails)
	{
		// Arrange
		const string SECRET = "/var/secret/audit.ndjson";
		List<ScriptedStream> failing = [];
		ScriptedStream healthy = new();
		int calls = 0;
		await using HashChainedAuditSink sink = new(
			() =>
			{
				if (Interlocked.Increment(ref calls) > 2)
				{
					return healthy;
				}

				IOException failure = new("cannot reach " + SECRET);
				ScriptedStream next = lengthFails ? new ScriptedStream { LengthFailure = failure } : new ScriptedStream { SeekFailure = failure };
				failing.Add(next);
				return next;
			},
			AuditChainHead.Genesis,
			maxPendingRecords: 8);

		// Act
		InvalidOperationException atStart = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(_started, Ct));
		InvalidOperationException atEnd = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sink.WriteAsync(Baseline, Ct));
		await sink.WriteAsync(Baseline, Ct);

		// Assert
		Assert.Equal(NOT_POSITIONED, atStart.Message);
		Assert.Equal(NOT_POSITIONED, atEnd.Message);
		Assert.Null(atStart.InnerException);
		Assert.Null(atEnd.InnerException);
		Assert.Equal([1, 1], failing.Select(static stream => stream.Disposals));
		Assert.Equal(0, failing.Sum(static stream => stream.WriteCalls));
		Assert.Equal(2, sink.DroppedRecords);
		Assert.False(sink.IsFaulted);
		Assert.Equal(1, sink.Head.Count);
		Assert.Single(Lines(healthy));
	}
}
