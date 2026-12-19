// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the second format of a record, which signs the protocol, the operation name and the access of a typed operation: when it is written, its exact line and hash, chains that mix it with the first format, and that no record can be changed
/// from one format to the other, or lose or gain one of the three members, and still verify.
/// </summary>
/// <remarks>
/// The literals are a chain of three records made by an independent implementation of the rule: the script of <see cref="HashChainedAuditRecordTests"/>, with the format text <c>GoldBull.NetTiller.AuditChain/2</c> and the protocol, the operation name
/// and the access, each a text, between the reason code and the duration for a record that has them. The first and the third record have none of the three and are records of the first format.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainFormatV2Tests
{
	private const string FIRST_HASH = "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2";

	private const string TYPED_HASH = "4e108a7e92ae34e8ff19d3085b4b345001e4213a613df85f0809a9cb7a81de90";

	private const string THIRD_HASH = "1adf19255dcd28056df2330f58e3a0002ad3707535a861b16185e25385c6a6f3";

	private const string FIRST_LINE = "{\"index\":0,\"previousHash\":\"0000000000000000000000000000000000000000000000000000000000000000\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"SendCommand\",\"host\":\"router-1.example.net\",\"port\":22,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":\"lab\",\"transport\":\"ssh\",\"commandCount\":3,\"isDryRun\":false,\"outcome\":\"Succeeded\",\"failureKind\":null,\"sequence\":42,\"actor\":\"alice\",\"reasonCode\":null,\"durationTicks\":15000000,\"hash\":\"ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2\"}";

	private const string TYPED_MEMBERS = "\"protocol\":\"echo\",\"operationName\":\"echo.set\",\"access\":\"Write\",";

	private const string TYPED_LINE = "{\"index\":1,\"previousHash\":\"ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"Management\",\"host\":\"router-1.example.net\",\"port\":830,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":\"lab\",\"transport\":\"echo\",\"commandCount\":0,\"isDryRun\":false,\"outcome\":\"Succeeded\",\"failureKind\":null,\"sequence\":43,\"actor\":\"alice\",\"reasonCode\":null," + TYPED_MEMBERS + "\"durationTicks\":15000000,\"hash\":\"4e108a7e92ae34e8ff19d3085b4b345001e4213a613df85f0809a9cb7a81de90\"}";

	private const string THIRD_LINE = "{\"index\":2,\"previousHash\":\"4e108a7e92ae34e8ff19d3085b4b345001e4213a613df85f0809a9cb7a81de90\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"SendCommand\",\"host\":\"rtr-3.example.net\",\"port\":22,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":\"lab\",\"transport\":\"ssh\",\"commandCount\":3,\"isDryRun\":false,\"outcome\":\"Failed\",\"failureKind\":\"ReadTimeout\",\"sequence\":44,\"actor\":\"bob\",\"reasonCode\":null,\"durationTicks\":15000000,\"hash\":\"1adf19255dcd28056df2330f58e3a0002ad3707535a861b16185e25385c6a6f3\"}";

	private static readonly AuditEvent _typed = Baseline with
	{
		Kind = DeviceOperationKind.Management,
		Port = 830,
		TransportName = "echo",
		CommandCount = 0,
		Sequence = 43,
		Protocol = "echo",
		OperationName = "echo.set",
		Access = DeviceOperationAccess.Write,
	};

	private static readonly AuditEvent _third = Baseline with { Host = "rtr-3.example.net", Outcome = AuditOutcome.Failed, FailureKind = NetTillerFailureKind.ReadTimeout, Sequence = 44, Actor = "bob" };

	/// <summary>
	/// Verifies that the events of a typed operation and of the command line make, in one chain, exactly the lines of the independent implementation: a record of the second format between two of the first, which are the bytes the first format always
	/// had.
	/// </summary>
	[Fact]
	public async Task WriteAsync_ForTypedAndCommandLineEvents_WritesTheExactMixedChain()
	{
		// Act
		string[] lines = await ChainOfAsync(Baseline, _typed, _third);

		// Assert
		Assert.Equal([FIRST_LINE, TYPED_LINE, THIRD_LINE], lines);
	}

	/// <summary>
	/// Verifies that the mixed chain of the independent implementation verifies, read as lines and as a stream, with the head of its last record.
	/// </summary>
	[Fact]
	public async Task Verify_AChainThatMixesTheFormats_IsValid()
	{
		// Arrange
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(FIRST_LINE + "\n" + TYPED_LINE + "\n" + THIRD_LINE + "\n"));

		// Act
		AuditChainVerification read = AuditChainVerifier.Verify([FIRST_LINE, TYPED_LINE, THIRD_LINE]);
		AuditChainVerification streamed = await AuditChainVerifier.VerifyAsync(stream, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(read.IsValid);
		Assert.Equal(new AuditChainHead(3, THIRD_HASH), read.Head);
		Assert.True(streamed.IsValid);
		Assert.Equal(read.Head, streamed.Head);
		Assert.Equal(stream.Length, streamed.ValidByteLength);
	}

	/// <summary>Gets the events that have one of the three members only, or the access that is not specified.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, AuditEvent> OneMemberOnly => new()
	{
		{ "protocol", Baseline with { Protocol = "echo" } },
		{ "operationName", Baseline with { OperationName = "echo.get" } },
		{ "access", Baseline with { Access = DeviceOperationAccess.Read } },
		{ "access not specified", Baseline with { Access = DeviceOperationAccess.Unspecified } },
	};

	/// <summary>
	/// Verifies that an event with any one of the three members is written in the second format, with the three members in their place and the missing ones as JSON null, and that the record verifies.
	/// </summary>
	/// <param name="member">The member the event has.</param>
	/// <param name="auditEvent">The event.</param>
	[Theory]
	[MemberData(nameof(OneMemberOnly))]
	public void Create_ForAnEventWithOneOfTheThreeMembers_WritesTheSecondFormat(string member, AuditEvent auditEvent)
	{
		// Act
		string line = LineOf(ChainRecord.Create(0, GENESIS, auditEvent));

		// Assert
		using JsonDocument document = JsonDocument.Parse(line);
		string[] members = [.. document.RootElement.EnumerateObject().Select(static entry => entry.Name)];
		Assert.True(
			members is [.., "reasonCode", "protocol", "operationName", "access", "durationTicks", "hash"],
			$"The record of an event with the {member} has the members {string.Join(',', members)}.");
		Assert.True(AuditChainVerifier.Verify([line]).IsValid);
	}

	/// <summary>Gets the changes of one character in one of the three members of the committed record.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, string> ChangedValues => new()
	{
		{ "\"protocol\":\"echo\"", "\"protocol\":\"ecro\"" },
		{ "\"operationName\":\"echo.set\"", "\"operationName\":\"echo.get\"" },
		{ "\"access\":\"Write\"", "\"access\":\"Writf\"" },
		{ "\"protocol\":\"echo\"", "\"protocol\":null" },
		{ "\"operationName\":\"echo.set\"", "\"operationName\":null" },
		{ "\"access\":\"Write\"", "\"access\":null" },
		{ "\"operationName\":\"echo.set\",\"access\":\"Write\"", "\"operationName\":\"Write\",\"access\":\"echo.set\"" },
	};

	/// <summary>
	/// Verifies that a change of one of the three members of a record of the second format is found at that record.
	/// </summary>
	/// <param name="written">The text of the committed record.</param>
	/// <param name="changed">The text it is changed to.</param>
	[Theory]
	[MemberData(nameof(ChangedValues))]
	public void Verify_WhenOneOfTheThreeMembersIsChanged_NamesTheRecord(string written, string changed)
	{
		// Act
		AuditChainVerification result = AuditChainVerifier.Verify([FIRST_LINE, Changed(TYPED_LINE, written, changed), THIRD_LINE]);

		// Assert
		Assert.Equal(AuditChainFailure.HashMismatch, result.Failure);
		Assert.Equal(1, result.Head.Count);
	}

	/// <summary>
	/// Verifies that a record of the second format whose three members are taken out, which is a record of the first format by its members, does not verify: the format is part of what is hashed.
	/// </summary>
	[Fact]
	public void Verify_WhenARecordIsDowngradedToTheFirstFormat_NamesTheRecord()
	{
		// Act
		AuditChainVerification result = AuditChainVerifier.Verify([FIRST_LINE, Changed(TYPED_LINE, TYPED_MEMBERS, string.Empty), THIRD_LINE]);

		// Assert
		Assert.Equal(AuditChainFailure.HashMismatch, result.Failure);
		Assert.Equal(1, result.Head.Count);
	}

	/// <summary>
	/// Verifies that a record that is downgraded and given the hash of its new content is found at the record after it, which names the hash that the record had.
	/// </summary>
	[Fact]
	public void Verify_WhenADowngradedRecordIsHashedAgain_NamesTheRecordAfterIt()
	{
		// Arrange
		string forged = LineOf(ChainRecord.Create(1, FIRST_HASH, _typed with { Protocol = null, OperationName = null, Access = null }));

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify([FIRST_LINE, forged, THIRD_LINE]);

		// Assert
		Assert.Equal(AuditChainFailure.LinkMismatch, result.Failure);
		Assert.Equal(2, result.Head.Count);
	}

	/// <summary>
	/// Verifies that a record of the first format that gains the three members does not verify, whether the members have values, when the hash is that of another format, or are null, which no record of the second format is written with.
	/// </summary>
	[Fact]
	public void Verify_WhenARecordOfTheFirstFormatGainsTheThreeMembers_NamesTheRecord()
	{
		// Arrange
		string withValues = Changed(FIRST_LINE, "\"durationTicks\"", TYPED_MEMBERS + "\"durationTicks\"");
		string withNulls = Changed(FIRST_LINE, "\"durationTicks\"", "\"protocol\":null,\"operationName\":null,\"access\":null,\"durationTicks\"");

		// Act
		AuditChainVerification values = AuditChainVerifier.Verify([withValues]);
		AuditChainVerification nulls = AuditChainVerifier.Verify([withNulls]);

		// Assert
		Assert.Equal(AuditChainFailure.HashMismatch, values.Failure);
		Assert.Equal(AuditChainFailure.Malformed, nulls.Failure);
	}

	/// <summary>Gets changes to the members of the committed records that leave neither format.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, string> NeitherFormat => new()
	{
		{ "\"protocol\":\"echo\",", "" },
		{ "\"operationName\":\"echo.set\",", "" },
		{ "\"access\":\"Write\",", "" },
		{ "\"protocol\":\"echo\",\"operationName\":\"echo.set\",", "\"operationName\":\"echo.set\",\"protocol\":\"echo\"," },
		{ TYPED_MEMBERS + "\"durationTicks\":15000000,", "\"durationTicks\":15000000," + TYPED_MEMBERS },
		{ "\"reasonCode\":null," + TYPED_MEMBERS, TYPED_MEMBERS + "\"reasonCode\":null," },
		{ TYPED_MEMBERS, TYPED_MEMBERS + TYPED_MEMBERS },
		{ "\"access\":\"Write\"", "\"access\":2" },
	};

	/// <summary>
	/// Verifies that a record with only some of the three members, or with the members out of their order, twice or of another type, is not a record.
	/// </summary>
	/// <param name="written">The text of the committed record.</param>
	/// <param name="changed">The text it is changed to.</param>
	[Theory]
	[MemberData(nameof(NeitherFormat))]
	public void Verify_WhenTheMembersAreOfNeitherFormat_IsMalformed(string written, string changed)
	{
		// Act
		AuditChainVerification result = AuditChainVerifier.Verify([FIRST_LINE, Changed(TYPED_LINE, written, changed), THIRD_LINE]);

		// Assert
		Assert.Equal(AuditChainFailure.Malformed, result.Failure);
		Assert.Equal(1, result.Head.Count);
	}

	/// <summary>
	/// Verifies that a chain whose last record is of the second format continues from its head after a restart, with records of both formats, and that a last record of the second format that was cut off is found, with the length of the records
	/// before it.
	/// </summary>
	[Fact]
	public async Task WriteAsync_ContinuingFromARecordOfTheSecondFormat_ExtendsTheChain()
	{
		// Arrange
		string written = FIRST_LINE + "\n" + TYPED_LINE + "\n";
		using MemoryStream destination = new();
		destination.Write(Encoding.UTF8.GetBytes(written));
		using MemoryStream torn = new(Encoding.UTF8.GetBytes(written[..^20]));
		AuditChainHead head = AuditChainVerifier.Verify([FIRST_LINE, TYPED_LINE]).Head;

		// Act
		await using (HashChainedAuditSink sink = new(() => destination, head, maxPendingRecords: 8))
		{
			await sink.WriteAsync(_third, TestContext.Current.CancellationToken);
			await sink.WriteAsync(_typed, TestContext.Current.CancellationToken);
		}

		AuditChainVerification cut = await AuditChainVerifier.VerifyAsync(torn, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new AuditChainHead(2, TYPED_HASH), head);
		string[] lines = Lines(destination);
		Assert.Equal(THIRD_LINE, lines[2]);
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
		Assert.Equal(AuditChainFailure.Malformed, cut.Failure);
		Assert.Equal(FIRST_LINE.Length + 1, cut.ValidByteLength);
	}

	/// <summary>
	/// Verifies that the three members count to the limit of a record: with the longest protocol and operation name and every other text as long as fits, the record is made at the limit and verifies, and one byte more is refused.
	/// </summary>
	[Fact]
	public void Create_ForARecordOfTheSecondFormatAtTheLimit_IsMade()
	{
		// Arrange
		const int LIMIT = 16384;
		AuditEvent typed = _typed with { Protocol = new string('p', 32), OperationName = new string('o', 64), Access = DeviceOperationAccess.Subscribe };
		int overhead = ChainRecord.Create(0, GENESIS, typed with { Host = string.Empty }).ToLine().Length - 1;

		// Act
		string longest = LineOf(ChainRecord.Create(0, GENESIS, typed with { Host = new string('h', LIMIT - overhead) }));
		Exception? refused = Record.Exception(() => ChainRecord.Create(0, GENESIS, typed with { Host = new string('h', LIMIT - overhead + 1) }));

		// Assert
		Assert.Equal(LIMIT, longest.Length);
		Assert.True(AuditChainVerifier.Verify([longest]).IsValid);
		Assert.IsType<InvalidOperationException>(refused);
	}

	// The line of a record without its line feed.
	private static string LineOf(ChainRecord record) => Encoding.UTF8.GetString(record.ToLine()).TrimEnd('\n');

	// A line with one text of it replaced, which has to be there exactly once: a change that changes nothing would pass any test of tampering.
	private static string Changed(string line, string written, string changed)
	{
		Assert.Equal(2, line.Split(written).Length);
		return line.Replace(written, changed, StringComparison.Ordinal);
	}
}
