// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of <see cref="AuditChainVerifier"/> over chains that the sink wrote: an unchanged chain, every tamper (edit of each protected member, deletion, reordering, duplication, an inserted foreign record, a changed link), the tamper that the chain cannot
/// see on its own (the tail cut off, and a tail that is chained again), records that are not records, the same checks through a stream, and that no message quotes the content of a record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainVerifierTests
{
	private const string INTACT = "The chain verifies: every record is well formed, in its place, linked to the one before it and hashed correctly.";

	private const string MALFORMED = "A record is not a well-formed record of the chain.";

	private const string INDEX = "A record is not at the position that its index gives: a record was deleted, inserted, repeated or moved.";

	private const string LINK = "A record does not link to the hash of the record before it.";

	private const string HASH = "The hash of a record is not the hash of its content: the record was changed.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the edits of one member of the third record (index 2) of the chain of five events, each as the text before, the text after and the name of the member.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, string, string> MemberEdits => new()
	{
		{ "timestamp", "\"timestamp\":\"2026-03-14T15:09:26.1234567Z\"", "\"timestamp\":\"2026-03-14T15:09:27.1234567Z\"" },
		{ "kind", "\"kind\":\"SendCommand\"", "\"kind\":\"SendConfig\"" },
		{ "host", "\"host\":\"charlie.example.net\"", "\"host\":\"charlie.example.org\"" },
		{ "port", "\"port\":24", "\"port\":25" },
		{ "deviceType", "\"deviceType\":\"cisco_ios\"", "\"deviceType\":\"linux\"" },
		{ "identity", "\"identity\":\"router-1.example.net:22\"", "\"identity\":\"router-9.example.net:22\"" },
		{ "credentialDomain", "\"credentialDomain\":\"lab\"", "\"credentialDomain\":\"prod\"" },
		{ "transport", "\"transport\":\"ssh\"", "\"transport\":\"telnet\"" },
		{ "commandCount", "\"commandCount\":3", "\"commandCount\":4" },
		{ "isDryRun", "\"isDryRun\":true", "\"isDryRun\":false" },
		{ "outcome", "\"outcome\":\"Succeeded\"", "\"outcome\":\"Failed\"" },
		{ "failureKind", "\"failureKind\":null", "\"failureKind\":\"ReadTimeout\"" },
		{ "sequence", "\"sequence\":9", "\"sequence\":10" },
		{ "actor", "\"actor\":\"alice\"", "\"actor\":\"bob\"" },
		{ "reasonCode", "\"reasonCode\":null", "\"reasonCode\":\"policy.blocked\"" },
		{ "durationTicks", "\"durationTicks\":15000000", "\"durationTicks\":15000001" },
	};

	/// <summary>Gets the changes of the second record (index 1) of a chain of three that make it something that is not a record of the chain, each as a name and the new text of the line.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, Func<string, string>> NotRecords => new()
	{
		{ "text that is not JSON", static _ => "this is not a record" },
		{ "an empty line", static _ => string.Empty },
		{ "a blank line", static _ => "   " },
		{ "a record cut short", static line => line[..^30] },
		{ "an array", static _ => "[1,2,3]" },
		{ "a number", static _ => "17" },
		{ "an empty object", static _ => "{}" },
		{ "a record without its hash", static line => line.Replace(",\"hash\":\"" + ValueOf(line, "hash") + "\"", string.Empty, StringComparison.Ordinal) },
		{ "a record without a member in the middle", static line => line.Replace("\"port\":23,", string.Empty, StringComparison.Ordinal) },
		{ "a record with an extra member at the end", static line => line[..^1] + ",\"note\":\"x\"}" },
		{ "a record with an extra member at the start", static line => "{\"note\":\"x\"," + line[1..] },
		{ "a record with a member renamed", static line => line.Replace("\"deviceType\":", "\"deviceKind\":", StringComparison.Ordinal) },
		{ "a record with its flag renamed", static line => line.Replace("\"isDryRun\":", "\"isDryrun\":", StringComparison.Ordinal) },
		{ "a record with null where a text is required", static line => line.Replace("\"host\":\"bravo.example.net\"", "\"host\":null", StringComparison.Ordinal) },
		{ "a record with a member twice", static line => line.Replace("\"port\":23,", "\"port\":23,\"port\":23,", StringComparison.Ordinal) },
		{ "a record with two members swapped", static line => line.Replace("\"host\":\"bravo.example.net\",\"port\":23", "\"port\":23,\"host\":\"bravo.example.net\"", StringComparison.Ordinal) },
		{ "a record with a number as text", static line => line.Replace("\"port\":23", "\"port\":\"23\"", StringComparison.Ordinal) },
		{ "a record with a fraction as a number", static line => line.Replace("\"port\":23", "\"port\":23.0", StringComparison.Ordinal) },
		{ "a record with an exponent as a number", static line => line.Replace("\"port\":23", "\"port\":2.3e1", StringComparison.Ordinal) },
		{ "a record with a number too large for its member", static line => line.Replace("\"port\":23", "\"port\":99999999999", StringComparison.Ordinal) },
		{ "a record with a flag as text", static line => line.Replace("\"isDryRun\":false", "\"isDryRun\":\"false\"", StringComparison.Ordinal) },
		{ "a record with a text where null may be", static line => line.Replace("\"failureKind\":\"ReadTimeout\"", "\"failureKind\":5", StringComparison.Ordinal) },
		{ "a record with text after the object", static line => line + "x" },
		{ "a record with a second object after the first", static line => line + line },
		{ "a record with a comment", static line => "/* x */" + line },
		{ "a record with a trailing comma", static line => line[..^1] + ",}" },
		{ "a record that is longer than the limit", static line => line.Replace("bravo.example.net", new string('b', 16400), StringComparison.Ordinal) },
	};

	private static async Task<string[]> FiveAsync() => await ChainOfAsync(FiveEvents());

	private static void AssertFailure(AuditChainVerification result, long index, AuditChainFailure failure, string message, string[] chain)
	{
		Assert.False(result.IsValid);
		Assert.Equal(failure, result.Failure);
		Assert.Equal(index, result.FirstBadIndex);
		Assert.Equal(index, result.Head.Count);
		Assert.Equal(index == 0 ? GENESIS : ValueOf(chain[index - 1], "hash"), result.Head.Hash);
		Assert.Equal(message, result.Message);
	}

	/// <summary>
	/// Verifies that a chain that nobody touched verifies: valid, no failure, no bad index, the head is the count of the records and the hash of the last one, and the message says that the chain verifies.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_OfAnUnchangedChain_IsValidWithTheCountAndTheHashOfTheLastRecord()
	{
		// Arrange
		string[] chain = await FiveAsync();

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(chain);

		// Assert
		Assert.True(result.IsValid);
		Assert.Equal(AuditChainFailure.None, result.Failure);
		Assert.Null(result.FirstBadIndex);
		Assert.Equal(5, result.Head.Count);
		Assert.Equal(ValueOf(chain[4], "hash"), result.Head.Hash);
		Assert.Equal(INTACT, result.Message);
	}

	/// <summary>
	/// Verifies that a chain of no records is valid and that its head is the genesis: an empty file cannot be told from a chain that was cut off at the first record, which is why a host that anchors the head keeps the count too.
	/// </summary>
	[Fact]
	public void Verify_OfAnEmptyChain_IsValidAndItsHeadIsTheGenesis()
	{
		// Arrange
		string[] chain = [];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(chain);

		// Assert
		Assert.True(result.IsValid);
		Assert.Equal(AuditChainHead.Genesis, result.Head);
		Assert.Equal(0, result.Head.Count);
		Assert.Equal(GENESIS, result.Head.Hash);
	}

	/// <summary>
	/// Verifies that editing any one protected member of a record fails the verification at the index of that record, with the reason that the hash is not that of the content and the head of the records that were good before it.
	/// </summary>
	/// <param name="member">The name of the member that is edited.</param>
	/// <param name="before">The text of the member in the line.</param>
	/// <param name="after">The text that replaces it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(MemberEdits))]
	public async Task Verify_WhenAMemberOfARecordIsEdited_FailsAtThatRecordWithTheHashMismatch(string member, string before, string after)
	{
		// Arrange
		string[] chain = await FiveAsync();
		string edited = chain[2].Replace(before, after, StringComparison.Ordinal);
		Assert.True(edited != chain[2], $"The edit of {member} found nothing to change.");
		string[] tampered = [chain[0], chain[1], edited, chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.HashMismatch, HASH, chain);
	}

	/// <summary>
	/// Verifies that editing the hash that a record carries fails at that record with the hash mismatch.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTheHashOfARecordIsEdited_FailsAtThatRecordWithTheHashMismatch()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string hash = ValueOf(chain[2], "hash");
		string[] tampered = [chain[0], chain[1], chain[2].Replace(hash, (hash[0] == 'a' ? 'b' : 'a') + hash[1..], StringComparison.Ordinal), chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.HashMismatch, HASH, chain);
	}

	/// <summary>
	/// Verifies that a record whose index is edited fails at that record with the index mismatch.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTheIndexOfARecordIsEdited_FailsAtThatRecordWithTheIndexMismatch()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[1], chain[2].Replace("\"index\":2", "\"index\":7", StringComparison.Ordinal), chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies that a record whose link to the record before it is edited fails at that record with the link mismatch (the hash it would have is checked after the link).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTheLinkOfARecordIsEdited_FailsAtThatRecordWithTheLinkMismatch()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string previous = ValueOf(chain[2], "previousHash");
		string[] tampered = [chain[0], chain[1], chain[2].Replace(previous, (previous[0] == 'a' ? 'b' : 'a') + previous[1..], StringComparison.Ordinal), chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.LinkMismatch, LINK, chain);
	}

	/// <summary>
	/// Verifies that deleting a record from the middle fails at the place where it was: the record that followed it has the wrong position.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsDeleted_FailsAtThePlaceWhereItWas()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[1], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies that deleting the first record fails at index 0, with the head of the genesis.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTheFirstRecordIsDeleted_FailsAtIndexZero()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[1], chain[2], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 0, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies that reordering two records fails at the first of the two places.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTwoRecordsAreReordered_FailsAtTheFirstOfTheirPlaces()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[2], chain[1], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies that repeating a record fails at the place of the copy.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsDuplicated_FailsAtThePlaceOfTheCopy()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[1], chain[2], chain[2], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 3, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies that a record of another chain that has the index of its place fails with the link mismatch: it does not follow the hash of the record before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordOfAnotherChainWithTheRightIndexIsInserted_FailsAtItWithTheLinkMismatch()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] foreign = await ChainOfAsync(Baseline with { Host = "foreign-0.example.net" }, Baseline with { Host = "foreign-1.example.net" });
		string[] tampered = [chain[0], foreign[1], chain[2], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.LinkMismatch, LINK, chain);
	}

	/// <summary>
	/// Verifies that a record of another chain that is put between two records, so the records after it are one place too late, fails with the index mismatch where the first record of the other chain is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordOfAnotherChainIsInsertedBetweenTwoRecords_FailsAtIt()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] foreign = await ChainOfAsync(Baseline with { Host = "foreign-0.example.net" });
		string[] tampered = [chain[0], chain[1], foreign[0], chain[2], chain[3], chain[4]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 2, AuditChainFailure.IndexMismatch, INDEX, chain);
	}

	/// <summary>
	/// Verifies the limit of the chain, which the remarks of the verifier state: when the tail is cut off the rest verifies, so the chain alone cannot tell, and the head and the count of what is left are not those of the original, which is what a host that
	/// keeps them outside the file compares.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenTheTailIsCutOff_IsStillValidAndOnlyTheHeadAndTheCountShowIt()
	{
		// Arrange
		string[] chain = await FiveAsync();
		AuditChainVerification original = AuditChainVerifier.Verify(chain);
		string[] truncated = [chain[0], chain[1], chain[2]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(truncated);

		// Assert
		Assert.True(result.IsValid);
		Assert.Equal(3, result.Head.Count);
		Assert.Equal(ValueOf(chain[2], "hash"), result.Head.Hash);
		Assert.NotEqual(original.Head, result.Head);
	}

	/// <summary>
	/// Verifies the second limit: the hash is not keyed, so whoever can write the file can change a record and chain all the records after it again, and the result verifies; only the head differs from the one that was kept outside the file. The test makes
	/// that tamper with the same record code as the sink.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsEditedAndTheTailIsChainedAgain_IsValidAndOnlyTheHeadShowsIt()
	{
		// Arrange
		AuditEvent[] events = FiveEvents();
		string[] chain = await ChainOfAsync(events);
		AuditChainVerification original = AuditChainVerifier.Verify(chain);
		AuditEvent[] forged = [.. events];
		forged[1] = forged[1] with { Outcome = AuditOutcome.Succeeded, FailureKind = null };
		string[] rechained = await ChainOfAsync(forged);

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(rechained);

		// Assert
		Assert.NotEqual(chain[1], rechained[1]);
		Assert.True(result.IsValid);
		Assert.Equal(5, result.Head.Count);
		Assert.NotEqual(original.Head.Hash, result.Head.Hash);
	}

	/// <summary>
	/// Verifies that a line that is not a record of the chain fails at its place with the malformed reason, whatever way it is wrong: not JSON, a member missing, extra, twice or in another place, a value of another type or form, text after the object, a comment
	/// and a line over the limit; nothing that is not hashed can ride along on a record that verifies.
	/// </summary>
	/// <param name="name">What is wrong with the record.</param>
	/// <param name="change">The change that makes the second record of a chain of three that.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(NotRecords))]
	public async Task Verify_WhenALineIsNotARecord_FailsAtItWithTheMalformedReason(string name, Func<string, string> change)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(change);
		string[] chain = await ChainOfAsync(FiveEvents()[..3]);
		string[] tampered = [chain[0], change(chain[1]), chain[2]];
		Assert.True(!string.IsNullOrEmpty(name) && tampered[1] != chain[1], $"The change '{name}' left the record as it was.");

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that a record that is missing from the sequence (a null element) fails at its place with the malformed reason.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsNull_FailsAtItWithTheMalformedReason()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string?[] tampered = [chain[0], null, chain[2]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered!);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that a text with a lone surrogate written as an escape is not a record: the reader refuses the escape, so the line fails at its place as malformed, and no text that is not valid Unicode ever reaches the hash.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenATextHoldsALoneSurrogate_FailsAtItsPlace()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[1].Replace("bravo.example.net", "bravo\\ud800.example.net", StringComparison.Ordinal), chain[2]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that no message quotes the content of a record: the content of the record that was edited (a host name that stands for secret text) is in no part of the result, and every message is the fixed text of its reason.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsEdited_QuotesNothingOfItsContent()
	{
		// Arrange
		string[] chain = await ChainOfAsync(Baseline with { Host = "canary-4711.example.net" }, Baseline with { Host = "canary-4712.example.net" });
		string[] tampered = [chain[0], chain[1].Replace("canary-4712", "canary-9999", StringComparison.Ordinal)];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		Assert.Equal(HASH, result.Message);
		Assert.DoesNotContain("canary", result.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", result.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a record whose text holds a letter outside ASCII, a character outside the first plane, quotes, a backslash and a control character verifies, from a sequence and from a stream, with the hash of the independent implementation: the escapes of the line and the
	/// text that is hashed agree.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_OfARecordWithNonAsciiAndEscapedText_Verifies()
	{
		// Arrange
		string[] chain = await ChainOfAsync(Baseline with { Host = "caf\u00e9 \"q\" \\ \U0001F600\t.example.net" });
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(chain[0] + "\n"));

		// Act
		AuditChainVerification fromSequence = AuditChainVerifier.Verify(chain);
		AuditChainVerification fromStream = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.True(fromSequence.IsValid);
		Assert.Equal("42919adc85a24531a28febb92c1f124ee12d10c04d7082513a0153648d23ef61", fromSequence.Head.Hash);
		Assert.Equal(fromSequence.Head, fromStream.Head);
	}

	/// <summary>
	/// Verifies that the verifier refuses a missing sequence and a missing stream.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WithoutRecords_Throws()
	{
		// Arrange
		IEnumerable<string>? records = null;
		Stream? stream = null;

		// Act
		ArgumentNullException fromSequence = Assert.Throws<ArgumentNullException>(() => AuditChainVerifier.Verify(records!));
		ArgumentNullException fromStream = await Assert.ThrowsAsync<ArgumentNullException>(() => AuditChainVerifier.VerifyAsync(stream!, Ct));

		// Assert
		Assert.Equal("records", fromSequence.ParamName);
		Assert.Equal("records", fromStream.ParamName);
	}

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

	/// <summary>
	/// Verifies that the result of a chain that verifies and the result of one that does not agree with their own parts: valid exactly when there is no failure and no bad index.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verification_IsValidExactlyWhenThereIsNoFailureAndNoBadIndex()
	{
		// Arrange
		string[] chain = await FiveAsync();

		// Act
		AuditChainVerification good = AuditChainVerifier.Verify(chain);
		AuditChainVerification bad = AuditChainVerifier.Verify([chain[1]]);

		// Assert
		Assert.True(good.IsValid && good.Failure == AuditChainFailure.None && good.FirstBadIndex is null);
		Assert.True(!bad.IsValid && bad.Failure != AuditChainFailure.None && bad.FirstBadIndex is not null);
	}
}
