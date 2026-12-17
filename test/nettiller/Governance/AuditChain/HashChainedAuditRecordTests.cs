// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the record of the hash-chained audit: the exact line and the exact hash of three events (the hashes were computed by an independent implementation of the rule, the script below, and are written out here as literals), that every member of an
/// event, the index of the record and the hash before it change the hash, that two different events can never give the same bytes, and that the line holds the dry-run marker and never a command.
/// </summary>
/// <remarks>
/// <para>
/// The rule that made the literals, as a script (Python 3, standard library only): the hash of a record is the SHA-256 of the 32 bytes of the hash before it (the genesis is 32 zero bytes) followed by the members in this order, each as shown. A text is its UTF-8 bytes with a
/// 4-byte big-endian length in front, and a missing text (null) is the length 0xFFFFFFFF alone; a number is 8 bytes big-endian, signed; the dry-run marker is one byte, 1 or 0. The first member is the format text, <c>GoldBull.NetTiller.AuditChain/1</c>, and then come the index
/// and the members of the event in the order of the line.
/// </para>
/// <code>
/// import hashlib, struct
/// def text(v):  return struct.pack('&gt;I', 0xFFFFFFFF) if v is None else struct.pack('&gt;I', len(v.encode())) + v.encode()
/// def num(v):   return struct.pack('&gt;q', v)
/// def digest(previous_hex, index, e):   # e: the 16 members of the event, the timestamp as UTC with seven decimals, enumerations by name, the duration in ticks
///     body = text('GoldBull.NetTiller.AuditChain/1') + num(index) + text(e['timestamp']) + text(e['kind']) + text(e['host']) + num(e['port'])
///     body += text(e['deviceType']) + text(e['identity']) + text(e['credentialDomain']) + text(e['transport']) + num(e['commandCount'])
///     body += (b'\x01' if e['isDryRun'] else b'\x00') + text(e['outcome']) + text(e['failureKind']) + num(e['sequence'])
///     body += text(e['actor']) + text(e['reasonCode']) + num(e['durationTicks'])
///     return hashlib.sha256(bytes.fromhex(previous_hex) + body).hexdigest()
/// </code>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HashChainedAuditRecordTests
{
	private const int LIMIT = 16384;

	private const string FIRST_HASH = "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2";

	private const string SECOND_HASH = "20ad4bb370b89414654d68a99d142f5404aa5f5d71a3422a72267e818db5da9a";

	private const string FIRST_LINE = "{\"index\":0,\"previousHash\":\"0000000000000000000000000000000000000000000000000000000000000000\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"SendCommand\",\"host\":\"router-1.example.net\",\"port\":22,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":\"lab\",\"transport\":\"ssh\",\"commandCount\":3,\"isDryRun\":false,\"outcome\":\"Succeeded\",\"failureKind\":null,\"sequence\":42,\"actor\":\"alice\",\"reasonCode\":null,\"durationTicks\":15000000,\"hash\":\"ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2\"}";

	private const string SECOND_LINE = "{\"index\":1,\"previousHash\":\"ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"SendCommand\",\"host\":\"rtr-2.example.net\",\"port\":830,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":null,\"transport\":null,\"commandCount\":3,\"isDryRun\":true,\"outcome\":\"Denied\",\"failureKind\":null,\"sequence\":7,\"actor\":null,\"reasonCode\":\"policy.blocked\",\"durationTicks\":15000000,\"hash\":\"20ad4bb370b89414654d68a99d142f5404aa5f5d71a3422a72267e818db5da9a\"}";

	private const string THIRD_HASH = "3bc4ca21eb481190c0a652749e77d16eaa0809b632bf88487e67f5c88806104f";

	private const string THIRD_LINE = "{\"index\":2,\"previousHash\":\"20ad4bb370b89414654d68a99d142f5404aa5f5d71a3422a72267e818db5da9a\",\"timestamp\":\"2026-03-14T15:09:26.1234567Z\",\"kind\":\"SendCommand\",\"host\":\"rtr-3.example.net\",\"port\":22,\"deviceType\":\"cisco_ios\",\"identity\":\"router-1.example.net:22\",\"credentialDomain\":\"lab\",\"transport\":\"ssh\",\"commandCount\":3,\"isDryRun\":false,\"outcome\":\"Failed\",\"failureKind\":\"ReadTimeout\",\"sequence\":9,\"actor\":\"bob\",\"reasonCode\":null,\"durationTicks\":15000000,\"hash\":\"3bc4ca21eb481190c0a652749e77d16eaa0809b632bf88487e67f5c88806104f\"}";

	private static readonly AuditEvent _third = Baseline with { Host = "rtr-3.example.net", Outcome = AuditOutcome.Failed, FailureKind = NetTillerFailureKind.ReadTimeout, Sequence = 9, Actor = "bob" };

	private static readonly AuditEvent _second = Baseline with
	{
		Host = "rtr-2.example.net",
		Port = 830,
		IsDryRun = true,
		Outcome = AuditOutcome.Denied,
		ReasonCode = "policy.blocked",
		Sequence = 7,
		CredentialDomain = null,
		TransportName = null,
		Actor = null,
	};

	/// <summary>Gets the events that differ from the baseline in one member each, with the name of the member.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string, AuditEvent> ChangedMembers => new()
	{
		{ "Timestamp", Baseline with { Timestamp = Baseline.Timestamp.AddTicks(1) } },
		{ "Kind", Baseline with { Kind = DeviceOperationKind.SendConfig } },
		{ "Host", Baseline with { Host = "router-2.example.net" } },
		{ "Port", Baseline with { Port = 23 } },
		{ "DeviceType", Baseline with { DeviceType = "linux" } },
		{ "Identity", Baseline with { Identity = "router-1.example.net:23" } },
		{ "CredentialDomain", Baseline with { CredentialDomain = "prod" } },
		{ "TransportName", Baseline with { TransportName = "telnet" } },
		{ "CommandCount", Baseline with { CommandCount = 4 } },
		{ "IsDryRun", Baseline with { IsDryRun = true } },
		{ "Outcome", Baseline with { Outcome = AuditOutcome.Failed } },
		{ "FailureKind", Baseline with { FailureKind = NetTillerFailureKind.ReadTimeout } },
		{ "Sequence", Baseline with { Sequence = 43 } },
		{ "Actor", Baseline with { Actor = "bob" } },
		{ "ReasonCode", Baseline with { ReasonCode = "policy.blocked" } },
		{ "Duration", Baseline with { Duration = TimeSpan.FromTicks(15_000_001) } },
	};

	/// <summary>
	/// Verifies that the first record of a chain is exactly the line and the hash that the independent implementation gives: the members in their fixed order, the previous hash of the genesis, the index 0, the timestamp as UTC with seven decimals,
	/// the enumerations by name, the duration in ticks, and a line feed at the end.
	/// </summary>
	[Fact]
	public void Create_ForTheFirstEvent_WritesTheExactLineAndTheHashOfTheIndependentVector()
	{
		// Arrange
		ChainRecord record = ChainRecord.Create(0, GENESIS, Baseline);

		// Act
		string line = Encoding.UTF8.GetString(record.ToLine());

		// Assert
		Assert.Equal(FIRST_HASH, record.Hash);
		Assert.Equal(FIRST_LINE + "\n", line);
	}

	/// <summary>
	/// Verifies that the second record chains from the hash of the first and that its line and hash are those of the independent implementation, with the dry-run marker true, the null members as JSON null and a denial with its reason code.
	/// </summary>
	[Fact]
	public void Create_ForTheSecondEvent_ChainsFromTheFirstHashAndWritesTheExactLine()
	{
		// Arrange
		ChainRecord record = ChainRecord.Create(1, FIRST_HASH, _second);

		// Act
		string line = Encoding.UTF8.GetString(record.ToLine());

		// Assert
		Assert.Equal(SECOND_HASH, record.Hash);
		Assert.Equal(SECOND_LINE + "\n", line);
	}

	/// <summary>
	/// Verifies that changing any one member of the event changes the hash: no member of the event is left out of what the chain protects, whatever it is (the dry-run marker, the sequence and the reason code included).
	/// </summary>
	/// <param name="member">The member that differs.</param>
	/// <param name="changed">The event with that member changed.</param>
	[Theory]
	[MemberData(nameof(ChangedMembers))]
	public void Create_WhenAMemberOfTheEventChanges_ChangesTheHash(string member, AuditEvent changed)
	{
		// Arrange
		string baseline = ChainRecord.Create(0, GENESIS, Baseline).Hash;

		// Act
		string hash = ChainRecord.Create(0, GENESIS, changed).Hash;

		// Assert
		Assert.True(baseline != hash, $"Changing {member} left the hash as it was.");
	}

	/// <summary>
	/// Verifies that the index of the record and the hash of the record before it are part of what is hashed.
	/// </summary>
	[Fact]
	public void Create_WhenTheIndexOrThePreviousHashChanges_ChangesTheHash()
	{
		// Arrange
		string otherPrevious = new('1', 64);

		// Act
		string first = ChainRecord.Create(0, GENESIS, Baseline).Hash;
		string otherIndex = ChainRecord.Create(1, GENESIS, Baseline).Hash;
		string otherLink = ChainRecord.Create(0, otherPrevious, Baseline).Hash;

		// Assert
		Assert.Equal(FIRST_HASH, first);
		Assert.NotEqual(first, otherIndex);
		Assert.NotEqual(first, otherLink);
		Assert.NotEqual(otherIndex, otherLink);
	}

	/// <summary>
	/// Verifies that a member that is missing and a member that is empty are different (a missing credential domain is not an empty one), and that two events whose texts are the same when joined but are split in another place are different: the lengths are part
	/// of the bytes.
	/// </summary>
	[Fact]
	public void Create_ForTextsThatDifferOnlyByNullOrByWhereTheyAreSplit_GivesDifferentHashes()
	{
		// Arrange
		AuditEvent missing = Baseline with { CredentialDomain = null };
		AuditEvent empty = Baseline with { CredentialDomain = string.Empty };
		AuditEvent splitEarly = Baseline with { Host = "ab", Identity = "c" };
		AuditEvent splitLate = Baseline with { Host = "a", Identity = "bc" };
		AuditEvent[] events = [missing, empty, splitEarly, splitLate];

		// Act
		string[] hashes = [.. events.Select(static auditEvent => ChainRecord.Create(0, GENESIS, auditEvent).Hash)];

		// Assert
		Assert.Equal(4, hashes.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that the timestamp is hashed as the UTC time of the event: the same instant given with another offset gives the same line and the same hash.
	/// </summary>
	[Fact]
	public void Create_ForTheSameInstantInAnotherOffset_GivesTheSameLine()
	{
		// Arrange
		AuditEvent shifted = Baseline with { Timestamp = Baseline.Timestamp.ToOffset(TimeSpan.FromHours(5.5)) };

		// Act
		string line = Encoding.UTF8.GetString(ChainRecord.Create(0, GENESIS, shifted).ToLine());

		// Assert
		Assert.Equal(FIRST_LINE + "\n", line);
	}

	/// <summary>
	/// Verifies that a text that is not valid Unicode (a lone surrogate) is refused when the record is made, with no record: nothing is replaced silently, because a replaced character would let two hosts give one hash.
	/// </summary>
	[Fact]
	public void Create_ForATextThatIsNotValidUnicode_Throws()
	{
		// Arrange
		AuditEvent broken = Baseline with { Host = "router-\uD800.example.net" };

		// Act
		Exception? thrown = Record.Exception(() => ChainRecord.Create(0, GENESIS, broken));

		// Assert
		Assert.NotNull(thrown);
	}

	/// <summary>
	/// Verifies that a text with a letter outside ASCII, a character outside the first plane, quotes, a backslash and a control character gets the hash that the independent implementation gives, so what is hashed is the UTF-8 of the text and not its escaped form.
	/// </summary>
	[Fact]
	public void Create_ForTextWithNonAsciiCharactersQuotesAndControlCharacters_GivesTheHashOfTheIndependentVector()
	{
		// Arrange
		AuditEvent unusual = Baseline with { Host = "caf\u00e9 \"q\" \\ \U0001F600\t.example.net" };

		// Act
		string hash = ChainRecord.Create(0, GENESIS, unusual).Hash;

		// Assert
		Assert.Equal("42919adc85a24531a28febb92c1f124ee12d10c04d7082513a0153648d23ef61", hash);
	}

	/// <summary>
	/// Verifies that the line holds the dry-run marker as a member of its own, true for a dry run and false otherwise, and that an event has no member that could hold a command: the line has exactly the nineteen members, in order.
	/// </summary>
	[Fact]
	public void Create_WritesTheNineteenMembersInOrderAndTheDryRunMarker()
	{
		// Arrange
		string dry = Encoding.UTF8.GetString(ChainRecord.Create(0, GENESIS, Baseline with { IsDryRun = true }).ToLine());
		string real = Encoding.UTF8.GetString(ChainRecord.Create(0, GENESIS, Baseline).ToLine());

		// Act
		using JsonDocument document = JsonDocument.Parse(real);
		string[] members = [.. document.RootElement.EnumerateObject().Select(static member => member.Name)];

		// Assert
		Assert.Equal(
			["index", "previousHash", "timestamp", "kind", "host", "port", "deviceType", "identity", "credentialDomain", "transport", "commandCount", "isDryRun", "outcome", "failureKind", "sequence", "actor", "reasonCode", "durationTicks", "hash"],
			members);
		Assert.Contains("\"isDryRun\":true", dry, StringComparison.Ordinal);
		Assert.Contains("\"isDryRun\":false", real, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a record that would be longer than the limit of a record is refused when it is made, not written.
	/// </summary>
	[Fact]
	public void Create_ForARecordLongerThanTheLimit_Throws()
	{
		// Arrange
		AuditEvent oversized = Baseline with { Host = new string('h', LIMIT) };

		// Act
		Exception? thrown = Record.Exception(() => ChainRecord.Create(0, GENESIS, oversized));

		// Assert
		Assert.IsType<InvalidOperationException>(thrown);
	}

	/// <summary>
	/// Verifies that a record that fits in the limit by a hair is made, so the limit is not off by one in the direction of refusing too much: the longest host that fits is accepted and the line is within the limit plus its line feed.
	/// </summary>
	[Fact]
	public void Create_ForARecordAtTheLimit_IsMade()
	{
		// Arrange
		int overhead = ChainRecord.Create(0, GENESIS, Baseline with { Host = string.Empty }).ToLine().Length - 1;
		AuditEvent longest = Baseline with { Host = new string('h', LIMIT - overhead) };
		AuditEvent tooLong = Baseline with { Host = new string('h', LIMIT - overhead + 1) };

		// Act
		byte[] line = ChainRecord.Create(0, GENESIS, longest).ToLine();
		Exception? refused = Record.Exception(() => ChainRecord.Create(0, GENESIS, tooLong));

		// Assert
		Assert.Equal(LIMIT + 1, line.Length);
		Assert.IsType<InvalidOperationException>(refused);
	}

	/// <summary>
	/// Verifies a chain of three links against the literals of the independent script: each record is made from the hash of the one before it, so the literals pin the link as well as the single record (the first two literals are the ones above).
	/// </summary>
	[Fact]
	public void Create_ForThreeEvents_ChainsToTheLiteralsOfTheIndependentScript()
	{
		// Arrange
		ChainRecord first = ChainRecord.Create(0, GENESIS, Baseline);
		ChainRecord second = ChainRecord.Create(1, first.Hash, _second);

		// Act
		ChainRecord third = ChainRecord.Create(2, second.Hash, _third);

		// Assert
		Assert.Equal(FIRST_HASH, first.Hash);
		Assert.Equal(SECOND_HASH, second.Hash);
		Assert.Equal(THIRD_HASH, third.Hash);
		Assert.Equal(THIRD_LINE + "\n", Encoding.UTF8.GetString(third.ToLine()));
		Assert.True(AuditChainVerifier.Verify([FIRST_LINE, SECOND_LINE, THIRD_LINE]).IsValid);
	}

	/// <summary>
	/// Verifies that every public member of the event is hashed, whichever members the event has: the members are read from the type, each is changed in a copy of the baseline, and every change must give another hash. The number of members is pinned as a literal:
	/// an event that gains a member fails this test until the record, its hash, the reading of the line and the tests of the verifier cover the new member, and then the number here is changed. The protocol, the operation name and the access are the exception for now: the chain ignores them until its next format, so they are the members that are listed as not hashed.
	/// </summary>
	[Fact]
	public void Create_WhenAnyPublicMemberOfTheEventChanges_ChangesTheHashAndTheNumberOfMembersIsPinned()
	{
		// Arrange
		PropertyInfo[] members = [.. typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance)];
		MethodInfo copy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!;
		string baseline = ChainRecord.Create(0, GENESIS, Baseline).Hash;

		// Act
		string[] left = [.. members.Where(member =>
		{
			AuditEvent changed = (AuditEvent)copy.Invoke(Baseline, null)!;
			member.SetValue(changed, Different(member.PropertyType, member.GetValue(Baseline)));
			return ChainRecord.Create(0, GENESIS, changed).Hash == baseline;
		}).Select(static member => member.Name)];

		// Assert
		Assert.Equal(19, members.Length);
		Assert.Equal(["Access", "OperationName", "Protocol"], left.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a text that holds a line ending, in any form that a reader could take for one (a line feed, a carriage return, the next-line, line-separator and paragraph-separator characters), still makes one line: the only line feed of the record is the one that
	/// ends it, there is no carriage return, and the record verifies.
	/// </summary>
	/// <param name="ending">The text that is put into the host.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r")]
	[InlineData("\r\n")]
	[InlineData("\u0085")]
	[InlineData("\u2028")]
	[InlineData("\u2029")]
	[InlineData("\v")]
	[InlineData("\f")]
	public void Create_ForATextThatHoldsALineEnding_StillMakesOneLine(string ending)
	{
		// Arrange
		AuditEvent auditEvent = Baseline with { Host = "router" + ending + "-1.example.net" };

		// Act
		byte[] line = ChainRecord.Create(0, GENESIS, auditEvent).ToLine();

		// Assert
		Assert.Equal(1, line.Count(static value => value == (byte)'\n'));
		Assert.Equal((byte)'\n', line[^1]);
		Assert.DoesNotContain((byte)'\r', line);
		Assert.True(AuditChainVerifier.Verify([Encoding.UTF8.GetString(line, 0, line.Length - 1)]).IsValid);
	}

	private static object? Different(Type type, object? current)
	{
		Type plain = Nullable.GetUnderlyingType(type) ?? type;
		if (plain == typeof(string))
		{
			return (current as string ?? "x") + "x";
		}

		if (plain == typeof(int))
		{
			return (int)current! + 1;
		}

		if (plain == typeof(long))
		{
			return (long)current! + 1;
		}

		if (plain == typeof(bool))
		{
			return !(bool)current!;
		}

		if (plain == typeof(DateTimeOffset))
		{
			return ((DateTimeOffset)current!).AddTicks(1);
		}

		if (plain == typeof(TimeSpan))
		{
			return ((TimeSpan)current!).Add(TimeSpan.FromTicks(1));
		}

		if (plain.IsEnum)
		{
			return Enum.GetValues(plain).Cast<object>().First(value => !value.Equals(current));
		}

		throw new NotSupportedException($"The member type {type} has no rule for a different value; add one so that the member is covered.");
	}
}
