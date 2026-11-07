// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of how the verifier reads: a torn last line, a record at the edge of the size limit and one byte over it, hashes that are written in capital letters, the same records written with other white space or other escapes, numbers that are written in a form that the
/// writer never uses, bytes that are not UTF-8, and the length of the records that verified (what a host cuts the destination to).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainVerifierReadingTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the forms of the number zero that the writer never uses, for the members that are zero in the first record.</summary>
	/// <value>The rows: the member, the text of the member as it is written, and the text that replaces it.</value>
	public static TheoryData<string, string, string> ZeroWrittenAnotherWay => new()
	{
		{ "index", "\"index\":0", "\"index\":-0" },
		{ "index", "\"index\":0", "\"index\":00" },
		{ "index", "\"index\":0", "\"index\":0.0" },
		{ "index", "\"index\":0", "\"index\":0e0" },
		{ "index", "\"index\":0", "\"index\":+0" },
		{ "commandCount", "\"commandCount\":0", "\"commandCount\":-0" },
		{ "commandCount", "\"commandCount\":0", "\"commandCount\":-0.0" },
		{ "sequence", "\"sequence\":0", "\"sequence\":-0" },
		{ "sequence", "\"sequence\":0", "\"sequence\":0E0" },
		{ "durationTicks", "\"durationTicks\":0", "\"durationTicks\":-0" },
	};

	/// <summary>Gets the forms of a number other than zero that the writer never uses, for the members of the second record.</summary>
	/// <value>The rows: the member, the text of the member as it is written, and the text that replaces it.</value>
	public static TheoryData<string, string, string> NumbersWrittenAnotherWay => new()
	{
		{ "port", "\"port\":23", "\"port\":023" },
		{ "port", "\"port\":23", "\"port\":+23" },
		{ "port", "\"port\":23", "\"port\":23.0" },
		{ "port", "\"port\":23", "\"port\":2.3e1" },
		{ "port", "\"port\":23", "\"port\":23e0" },
		{ "port", "\"port\":23", "\"port\":230e-1" },
		{ "port", "\"port\":23", "\"port\":23E0" },
		{ "sequence", "\"sequence\":7", "\"sequence\":7.0" },
		{ "sequence", "\"sequence\":7", "\"sequence\":0007" },
		{ "durationTicks", "\"durationTicks\":15000000", "\"durationTicks\":1.5e7" },
		{ "durationTicks", "\"durationTicks\":15000000", "\"durationTicks\":15000000.0" },
	};

	/// <summary>Gets the changes of the second record of a chain that write the same values another way, each as a name and the new text of the line: the values and so the hashes are the same.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, Func<string, string>> SameValuesWrittenAnotherWay => new()
	{
		{ "spaces after the colons and the commas", static line => line.Replace(",\"", ", \"", StringComparison.Ordinal).Replace("\":", "\": ", StringComparison.Ordinal) },
		{ "a tab and a space after the opening brace", static line => line.Replace("{", "{\t ", StringComparison.Ordinal) },
		{ "spaces after the closing brace", static line => line + "  " },
		{ "a non-ASCII character written as itself", static line => line.Replace("\\u00E9", "\u00E9", StringComparison.Ordinal) },
		{ "a non-ASCII escape with lower case digits", static line => line.Replace("\\u00E9", "\\u00e9", StringComparison.Ordinal) },
		{ "an escaped member name", static line => line.Replace("\"index\"", "\"\\u0069ndex\"", StringComparison.Ordinal) },
		{ "an escaped letter in a value", static line => line.Replace("\"alice\"", "\"\\u0061lice\"", StringComparison.Ordinal) },
	};

	/// <summary>Gets the byte sequences that are not UTF-8, each of which replaces the letter b of the host of the second record.</summary>
	/// <value>The rows: a name and the bytes.</value>
	public static TheoryData<string, byte[]> BytesThatAreNotUtf8 => new()
	{
		{ "a byte that cannot start a character", [0xFF] },
		{ "an overlong form of the solidus", [0xC0, 0xAF] },
		{ "a surrogate written as UTF-8", [0xED, 0xA0, 0x80] },
		{ "a five-byte form", [0xF8, 0x88, 0x80, 0x80, 0x80] },
		{ "a continuation byte alone", [0x80] },
		{ "a character that is cut short", [0xE2, 0x82] },
	};

	private static async Task<string[]> SixAsync() => await ChainOfAsync([.. FiveEvents(), Baseline with { Sequence = 100, Host = "foxtrot.example.net" }]);

	private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

	private static byte[] Joined(IEnumerable<string> lines, string ending = "\n") => Bytes(string.Concat(lines.Select(line => line + ending)));

	/// <summary>
	/// Verifies that a last line that was cut off (no line feed, the record is not complete) is a record that is not well formed, through a stream, however the stream hands out its bytes: the verification fails at that line, the head is the five records before it, and
	/// the length of what verified is the five records with their line feeds, which is what a host cuts the destination to.
	/// </summary>
	/// <param name="chunk">The most bytes that one read of the stream returns.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(4096)]
	[InlineData(7)]
	public async Task VerifyAsync_OfFiveRecordsAndATornSixthWithoutALineFeed_FailsAtTheSixthAndKeepsTheLengthOfTheFive(int chunk)
	{
		// Arrange
		string[] chain = await SixAsync();
		byte[] five = Joined(chain[..5]);
		using ChunkedStream stream = new([.. five, .. Bytes(chain[5])[..40]], chunk);

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.False(result.IsValid);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(5, result.FirstBadIndex);
		Assert.Equal(5, result.Head.Count);
		Assert.Equal(ValueOf(chain[4], "hash"), result.Head.Hash);
		Assert.Equal(five.Length, result.ValidByteLength);
	}

	/// <summary>
	/// Verifies the edge of the size limit with a record whose hash is right: a record that is written with white space until it is exactly as long as the limit verifies, and one byte longer is a record that is not well formed, through the sequence and through the stream,
	/// so that the limit that the stream reader keeps in memory is the limit of both.
	/// </summary>
	/// <param name="length">The length of the line in bytes, without its line ending.</param>
	/// <param name="valid">Whether the record verifies.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(16384, true)]
	[InlineData(16385, false)]
	public async Task Verify_OfAValidRecordPaddedWithWhiteSpace_VerifiesAtTheLimitAndIsMalformedOneByteOverIt(int length, bool valid)
	{
		// Arrange
		string[] chain = await SixAsync();
		string padded = "{" + new string(' ', length - chain[0].Length) + chain[0][1..];
		using MemoryStream stream = new(Joined([padded]));

		// Act
		AuditChainVerification fromSequence = AuditChainVerifier.Verify([padded]);
		AuditChainVerification fromStream = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.Equal(length, Bytes(padded).Length);
		Assert.Equal(valid, fromSequence.IsValid);
		Assert.Equal(valid, fromStream.IsValid);
		Assert.Equal(valid ? 1 : 0, fromSequence.Head.Count);
		Assert.Equal(valid ? 1 : 0, fromStream.Head.Count);
		Assert.Equal(valid ? AuditChainFailure.None : AuditChainFailure.Malformed, fromStream.Failure);
	}

	/// <summary>
	/// Verifies that a hash written in capital letters is not the hash: a previous hash in capitals is a record that does not link to the hash before it, and a hash in capitals is a record whose hash is not the hash of its content, so a record cannot carry text that is not
	/// the text that the writer made.
	/// </summary>
	/// <param name="member">The member that is written in capitals.</param>
	/// <param name="failure">The reason that is expected.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("previousHash", AuditChainFailure.LinkMismatch)]
	[InlineData("hash", AuditChainFailure.HashMismatch)]
	public async Task Verify_WhenAHashIsWrittenInCapitalLetters_FailsAtThatRecord(string member, AuditChainFailure failure)
	{
		// Arrange
		string[] chain = await SixAsync();
		string value = ValueOf(chain[2], member);
		string[] changed = [.. chain];
		changed[2] = chain[2].Replace(value, value.ToUpperInvariant(), StringComparison.Ordinal);

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(changed);

		// Assert
		Assert.NotEqual(value, value.ToUpperInvariant());
		Assert.NotEqual(chain[2], changed[2]);
		Assert.Equal(failure, result.Failure);
		Assert.Equal(2, result.FirstBadIndex);
	}

	/// <summary>
	/// Verifies what the remarks of the verifier say about the form of a record: the same values written with other white space or other escapes (a space after a colon, a character written as itself or as an escape in either case, an escaped member name) are the same
	/// record and verify, with the same head, because the hash is made from the values and not from the text of the line.
	/// </summary>
	/// <param name="name">What is written another way.</param>
	/// <param name="change">The change of the text of the line.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(SameValuesWrittenAnotherWay))]
	public async Task Verify_OfARecordWithTheSameValuesWrittenAnotherWay_Verifies(string name, Func<string, string> change)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(change);
		string[] chain = await ChainOfAsync([Baseline with { Sequence = 1 }, Baseline with { Sequence = 7, Host = "caf\u00E9.example.net" }, Baseline with { Sequence = 3 }]);
		string[] written = [.. chain];
		written[1] = change(chain[1]);

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(written);

		// Assert
		Assert.NotEqual(chain[1], written[1]);
		Assert.True(result.IsValid, name);
		Assert.Equal(AuditChainVerifier.Verify(chain).Head, result.Head);
	}

	/// <summary>
	/// Verifies that a zero that is written as another form of the number (minus zero, leading zeros, a fraction, an exponent, a plus sign) is a record that is not well formed: a number is read only in the one form that the writer uses, so that nothing that the hash does not
	/// cover can ride along on a record that verifies.
	/// </summary>
	/// <param name="member">The member of the first record.</param>
	/// <param name="written">The text of the member as the writer wrote it.</param>
	/// <param name="replacement">The text that replaces it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(ZeroWrittenAnotherWay))]
	public async Task Verify_WhenAZeroIsWrittenAnotherWay_FailsAtThatRecordAsMalformed(string member, string written, string replacement)
	{
		// Arrange
		string[] chain = await ChainOfAsync([Baseline with { Sequence = 0, CommandCount = 0, Duration = TimeSpan.Zero }, Baseline]);
		string[] changed = [.. chain];
		changed[0] = chain[0].Replace(written, replacement, StringComparison.Ordinal);

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(changed);

		// Assert
		Assert.NotEqual(chain[0], changed[0]);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(0, result.FirstBadIndex);
		Assert.True(AuditChainVerifier.Verify(chain).IsValid, member);
	}

	/// <summary>
	/// Verifies that a number other than zero that is written in a form that the writer never uses (leading zeros, a plus sign, a fraction, an exponent in either case) is a record that is not well formed, whatever the member.
	/// </summary>
	/// <param name="member">The member of the second record.</param>
	/// <param name="written">The text of the member as the writer wrote it.</param>
	/// <param name="replacement">The text that replaces it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(NumbersWrittenAnotherWay))]
	public async Task Verify_WhenANumberIsWrittenAnotherWay_FailsAtThatRecordAsMalformed(string member, string written, string replacement)
	{
		// Arrange
		string[] chain = await ChainOfAsync([Baseline, Baseline with { Port = 23, Sequence = 7 }, Baseline]);
		string[] changed = [.. chain];
		changed[1] = chain[1].Replace(written, replacement, StringComparison.Ordinal);

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(changed);

		// Assert
		Assert.NotEqual(chain[1], changed[1]);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(1, result.FirstBadIndex);
		Assert.True(AuditChainVerifier.Verify(chain).IsValid, member);
	}

	/// <summary>
	/// Verifies that bytes that are not UTF-8 in a record that is read from a stream make a record that is not well formed and never an exception: the verification fails at that record with the head of the records before it.
	/// </summary>
	/// <param name="name">What the bytes are.</param>
	/// <param name="bytes">The bytes that replace the letter b of the host.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(BytesThatAreNotUtf8))]
	public async Task VerifyAsync_OfARecordWithBytesThatAreNotUtf8_FailsAtThatRecordAsMalformed(string name, byte[] bytes)
	{
		// Arrange
		string[] chain = await SixAsync();
		byte[] first = Joined(chain[..1]);
		byte[] second = Bytes(chain[1]);
		int at = Array.IndexOf(second, (byte)'b');
		using MemoryStream stream = new([.. first, .. second[..at], .. bytes, .. second[(at + 1)..], .. Bytes("\n"), .. Joined(chain[2..])]);

		// Act
		AuditChainVerification? result = null;
		Exception? thrown = await Record.ExceptionAsync(async () => result = await AuditChainVerifier.VerifyAsync(stream, Ct));

		// Assert
		Assert.Null(thrown);
		Assert.NotNull(result);
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(1, result.FirstBadIndex);
		Assert.Equal(first.Length, result.ValidByteLength);
		Assert.True(result.FirstBadIndex == 1, name);
	}

	/// <summary>
	/// Pins what the verifier does with a byte-order mark at the start of a destination: the three bytes are not a record, so the first record is not well formed, the verification fails at index zero and the length that verified is zero. A host that cuts a destination to
	/// that length would empty it, which is why the remarks tell it to cut only when the bytes after the length are one partial last line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task VerifyAsync_OfAChainThatStartsWithAByteOrderMark_FailsAtTheFirstRecordWithALengthOfZero()
	{
		// Arrange
		string[] chain = await SixAsync();
		using MemoryStream stream = new([0xEF, 0xBB, 0xBF, .. Joined(chain[..2])]);

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(0, result.FirstBadIndex);
		Assert.Equal(0, result.ValidByteLength);
		Assert.Equal(AuditChainHead.Genesis, result.Head);
	}

	/// <summary>
	/// Verifies the length of the records that verified, in bytes with their line endings, for a chain that verifies: with line feeds, with carriage returns before them, and with no line ending after the last record, the length is the length of the whole stream.
	/// </summary>
	/// <param name="ending">The line ending of every line, and of the last line unless it is left out.</param>
	/// <param name="lastEnding">The line ending of the last line.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("\n", "\n")]
	[InlineData("\r\n", "\r\n")]
	[InlineData("\n", "")]
	public async Task VerifyAsync_OfAChainThatVerifies_GivesTheLengthOfTheWholeStream(string ending, string lastEnding)
	{
		// Arrange
		string[] chain = await ChainOfAsync([Baseline, Baseline with { Host = "caf\u00E9.example.net" }, Baseline]);
		byte[] content = [.. Joined(chain[..2], ending), .. Bytes(chain[2] + lastEnding)];
		using MemoryStream stream = new(content);

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.True(result.IsValid);
		Assert.Equal(3, result.Head.Count);
		Assert.Equal(content.Length, result.ValidByteLength);
	}

	/// <summary>
	/// Verifies the length of the records that verified for a chain that does not verify: it is the bytes of the records before the first record that is wrong, each with its line feed, whether the record that is wrong is the first one (nothing verified) or a later one.
	/// </summary>
	/// <param name="bad">The index of the record that is changed.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	public async Task VerifyAsync_OfAChainWithARecordThatIsWrong_GivesTheLengthOfTheRecordsBeforeIt(int bad)
	{
		// Arrange
		string[] chain = await SixAsync();
		string[] changed = [.. chain];
		changed[bad] = chain[bad].Replace("\"port\":2", "\"port\":3", StringComparison.Ordinal);
		using MemoryStream stream = new(Joined(changed));

		// Act
		AuditChainVerification result = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.NotEqual(chain[bad], changed[bad]);
		Assert.Equal(AuditChainFailure.HashMismatch, result.Failure);
		Assert.Equal(bad, result.FirstBadIndex);
		Assert.Equal(Joined(chain[..bad]).Length, result.ValidByteLength);
	}

	/// <summary>
	/// Verifies the length of the records that verified for a sequence of lines: each line counts as its bytes (not its characters) and one line feed, the length that the lines have when they are written to a destination, and an empty sequence is zero.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_OfASequence_GivesTheBytesOfItsLinesWithOneLineFeedEach()
	{
		// Arrange
		string[] written = await ChainOfAsync([Baseline, Baseline with { Host = "caf\u00E9.example.net" }, Baseline]);
		string[] chain = [written[0], written[1].Replace("\\u00E9", "\u00E9", StringComparison.Ordinal), written[2]];

		// Act
		AuditChainVerification all = AuditChainVerifier.Verify(chain);
		AuditChainVerification none = AuditChainVerifier.Verify([]);
		AuditChainVerification some = AuditChainVerifier.Verify([chain[0], chain[1], "not a record"]);

		// Assert
		Assert.Equal(Joined(chain).Length, all.ValidByteLength);
		Assert.Equal(0, none.ValidByteLength);
		Assert.Equal(Joined(chain[..2]).Length, some.ValidByteLength);
		Assert.True(Bytes(chain[1]).Length > chain[1].Length);
	}
}
