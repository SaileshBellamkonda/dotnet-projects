// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class AuditChainVerifierTests
{
	/// <summary>
	/// Verifies that a stream of lines gives the same result as the sequence of the same lines, for a chain that verifies and for one that does not, and that the stream is left open for the caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfAStream_GivesTheResultOfTheSameLinesAndLeavesTheStreamOpen()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using MemoryStream intact = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n"));
		using MemoryStream tampered = new(Encoding.UTF8.GetBytes(string.Join('\n', [chain[0], chain[1], chain[3], chain[4]]) + "\n"));

		// Act
		AuditChainVerification valid = await AuditChainVerifier.VerifyAsync(intact, Ct);
		AuditChainVerification broken = await AuditChainVerifier.VerifyAsync(tampered, Ct);

		// Assert
		Assert.True(valid.IsValid);
		Assert.Equal(AuditChainVerifier.Verify(chain).Head, valid.Head);
		AssertFailure(broken, 2, AuditChainFailure.IndexMismatch, INDEX, chain);
		Assert.True(intact.CanRead);
	}

	/// <summary>
	/// Verifies that the end of the lines does not matter to a chain that verifies: a carriage return and a line feed, and no line feed after the last record, are accepted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_WithCarriageReturnsOrNoFinalLineFeed_StillVerifies()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using MemoryStream windows = new(Encoding.UTF8.GetBytes(string.Join("\r\n", chain) + "\r\n"));
		using MemoryStream unterminated = new(Encoding.UTF8.GetBytes(string.Join('\n', chain)));

		// Act
		AuditChainVerification fromWindows = await AuditChainVerifier.VerifyAsync(windows, Ct);
		AuditChainVerification fromUnterminated = await AuditChainVerifier.VerifyAsync(unterminated, Ct);

		// Assert
		Assert.True(fromWindows.IsValid);
		Assert.Equal(5, fromWindows.Head.Count);
		Assert.True(fromUnterminated.IsValid);
		Assert.Equal(5, fromUnterminated.Head.Count);
	}

	/// <summary>
	/// Verifies that an empty stream is a chain of no records and that a blank line after the last record is a record that is not one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfAnEmptyStreamIsEmptyAndABlankLineIsMalformed()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using MemoryStream empty = new();
		using MemoryStream blank = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n\n"));

		// Act
		AuditChainVerification fromEmpty = await AuditChainVerifier.VerifyAsync(empty, Ct);
		AuditChainVerification fromBlank = await AuditChainVerifier.VerifyAsync(blank, Ct);

		// Assert
		Assert.True(fromEmpty.IsValid);
		Assert.Equal(AuditChainHead.Genesis, fromEmpty.Head);
		AssertFailure(fromBlank, 5, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that a source that returns one byte at a time (a line is split in every possible place) gives the result of the whole text, for a chain that is longer than one buffer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfASourceThatReturnsOneByteAtATime_VerifiesALongChain()
	{
		// Arrange
		AuditEvent[] events = [.. Enumerable.Range(0, 120).Select(static number => Baseline with { Sequence = number, Port = 1 + number })];
		string[] chain = await ChainOfAsync(events);
		using ChunkedStream source = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n"), chunk: 1);

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(source, Ct);

		// Assert
		Assert.True(result.IsValid);
		Assert.Equal(120, result.Head.Count);
		Assert.Equal(ValueOf(chain[119], "hash"), result.Head.Hash);
	}

	/// <summary>
	/// Verifies that a source with a line that never ends is refused after the limit of a record and a line ending, and not read further: the verifier does not buffer what it is given without bound.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfALineThatNeverEnds_FailsAtItAndReadsNoMoreThanTheLimit()
	{
		// Arrange
		using ChunkedStream source = new(Enumerable.Repeat((byte)'x', 5_000_000).ToArray(), chunk: 4096);

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(source, Ct);

		// Assert
		Assert.False(result.IsValid);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(0, result.FirstBadIndex);
		Assert.True(source.BytesRead <= 16386, $"The verifier read {source.BytesRead} bytes of a line that never ends.");
	}

	/// <summary>
	/// Verifies that the longest record that the sink may write (the limit and its line ending) verifies through the stream, so the limit of the reader is not smaller than the limit of the writer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfARecordAtTheLimit_Verifies()
	{
		// Arrange
		int overhead = ChainRecord.Create(0, GENESIS, Baseline with { Host = string.Empty }).ToLine().Length - 1;
		AuditEvent longest = Baseline with { Host = new string('h', 16384 - overhead) };
		string[] chain = await ChainOfAsync(longest, Baseline);
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(string.Join("\r\n", chain) + "\r\n"));

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.Equal(16384, Encoding.UTF8.GetByteCount(chain[0]));
		Assert.True(result.IsValid);
		Assert.Equal(2, result.Head.Count);
	}

	/// <summary>
	/// Verifies that the verification of a stream stops when the token is canceled.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_WithACanceledToken_Throws()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n"));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		Exception? thrown = await Record.ExceptionAsync(() => AuditChainVerifier.VerifyAsync(stream, canceled.Token));

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(thrown);
	}

	/// <summary>
	/// Verifies that the verifier stops on a canceled token by itself when the stream does not look at the token.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_WithACanceledTokenAndAStreamThatIgnoresIt_Throws()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using ChunkedStream source = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n"), chunk: 4096, ignoreToken: true);
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		Exception? thrown = await Record.ExceptionAsync(() => AuditChainVerifier.VerifyAsync(source, canceled.Token));

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(thrown);
		Assert.Equal(0, source.BytesRead);
	}

	/// <summary>
	/// Verifies that a token that is canceled while a read is under way stops the verification with the cancellation: the read is handed the token of the caller (which is what lets a stream that supports it end the read), and when the token is canceled the
	/// verification ends with the cancellation.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The verification is awaited, after the release of the source, before the source and the token source are disposed.")]
	public async Task VerifyAsync_WhenTheTokenIsCanceledWhileAReadIsWaiting_HandsTheTokenToTheReadAndStopsWithTheCancellation()
	{
		// Arrange
		string[] chain = await FiveAsync();
		using ChunkedStream source = new(Encoding.UTF8.GetBytes(string.Join('\n', chain) + "\n"), chunk: 4096, hangAtTheEnd: true);
		using CancellationTokenSource canceled = new();
		Task<AuditChainVerification> verification = AuditChainVerifier.VerifyAsync(source, canceled.Token);
		await source.ReadWaiting.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		bool handed = source.LastReadToken == canceled.Token;

		// Act
		await canceled.CancelAsync();
		source.Release();
		Exception? thrown = await Record.ExceptionAsync(async () => await verification);

		// Assert
		Assert.True(handed, "The read was not handed the token of the caller.");
		Assert.IsAssignableFrom<OperationCanceledException>(thrown);
	}
}
