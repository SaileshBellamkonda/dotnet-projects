// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using UsmVectors = GoldBull.NetTiller.Protocol.Snmp.Security.UsmVectors;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>Tests of <see cref="SnmpV3Agent"/> against the published vectors and against messages derived by hand from the RFCs.</summary>
public sealed partial class LoopbackSnmpAgentTests
{
	private const string DESCRIPTION = "1.3.6.1.2.1.1.1.0";

	private const byte RESPONSE = 0xA2;

	private static byte[] EngineId => UsmVectors.Hex(UsmVectors.ENGINE_ID);

	// The user of the vector messages: "maplesyrup" authenticates and "newsyrup" encrypts.
	private static SnmpV3Agent Engine(
		ManualTimeProvider time,
		AgentAuthProtocol authProtocol = AgentAuthProtocol.Sha1,
		AgentPrivProtocol privProtocol = AgentPrivProtocol.Aes128)
	{
		SnmpAgentTable variables = new();
		variables.Add(DESCRIPTION, MiniBer.OctetString("agent"u8));
		SnmpV3Agent engine = new(variables, time, EngineId);
		engine.AddUser("tester", authProtocol, "maplesyrup", privProtocol, "newsyrup");
		return engine;
	}

	private static AgentV3Message Reply(SnmpV3Agent engine, byte[] request) => AgentV3Message.Read(Assert.IsType<byte[]>(engine.Answer(request)));

	private static byte[] Sign(AgentV3Message message, AgentAuthProtocol protocol = AgentAuthProtocol.Sha1)
	{
		AgentV3Message zeroed = message with { Mac = new byte[AgentUsmCrypto.MacLength(protocol)] };
		return (zeroed with { Mac = AgentUsmCrypto.Mac(protocol, AgentUsmCrypto.Localize(protocol, "maplesyrup", EngineId), zeroed.Encode()) }).Encode();
	}

	private static void AssertSigned(AgentV3Message message, AgentAuthProtocol protocol = AgentAuthProtocol.Sha1) =>
		Assert.Equal(message.Encode(), Sign(message, protocol));

	private static (string Counter, long RequestId) ReadReport(AgentV3Message message)
	{
		byte[] pdu = AgentV3Message.ReadScopedPdu(message.Data).Pdu;
		MiniBer.Element report = Assert.Single(MiniBer.Read(pdu));
		Assert.Equal(0xA8, report.Tag);
		List<MiniBer.Element> fields = MiniBer.Read(report.Content);
		List<MiniBer.Element> binding = MiniBer.Read(Assert.Single(MiniBer.Read(fields[3].Content)).Content);
		return (MiniBer.ToOid(binding[0].Content), MiniBer.ToInteger(fields[0].Content));
	}

	private static byte[] Decrypt(AgentV3Message message, AgentPrivProtocol protocol) => AgentUsmCrypto.Crypt(
		protocol,
		UsmVectors.Hex(UsmVectors.SHA_NEW)[..16],
		message.Boots,
		message.Time,
		message.Salt,
		Assert.Single(MiniBer.Read(message.Data)).Content,
		encrypt: false);

	[Theory]
	[InlineData(nameof(AgentAuthProtocol.Md5), "maplesyrup", UsmVectors.MD5_MAPLE)]
	[InlineData(nameof(AgentAuthProtocol.Sha1), "maplesyrup", UsmVectors.SHA_MAPLE)]
	[InlineData(nameof(AgentAuthProtocol.Md5), "newsyrup", "87021d7bd9d101ba05ea6e3bf9d9bd4a")]
	[InlineData(nameof(AgentAuthProtocol.Sha1), "newsyrup", UsmVectors.SHA_NEW)]
	[InlineData(nameof(AgentAuthProtocol.Sha256), "maplesyrup", UsmVectors.SHA256_MAPLE)]
	public void Localize_GivesThePublishedKeys(string protocol, string password, string expected) =>
		Assert.Equal(UsmVectors.Hex(expected), AgentUsmCrypto.Localize(Enum.Parse<AgentAuthProtocol>(protocol), password, EngineId));

	// RFC 2202, test case 5 of both hashes.
	[Theory]
	[InlineData(nameof(AgentAuthProtocol.Md5), 16, "56461ef2342edc00f9bab995")]
	[InlineData(nameof(AgentAuthProtocol.Sha1), 20, "4c1a03424b55e07fe7f27be1")]
	public void Mac_IsCutTo12Octets(string protocol, int keyLength, string expected)
	{
		byte[] key = [.. Enumerable.Repeat((byte)0x0C, keyLength)];

		Assert.Equal(UsmVectors.Hex(expected), AgentUsmCrypto.Mac(Enum.Parse<AgentAuthProtocol>(protocol), key, Encoding.ASCII.GetBytes("Test With Truncation")));
	}

	// NIST SP 800-38A F.3.13 and F.3.14, whole and cut inside the second block.
	[Theory]
	[InlineData(64)]
	[InlineData(20)]
	public void Cfb_GivesThePublishedBlocks(int length)
	{
		byte[] key = UsmVectors.Hex("2b7e151628aed2a6abf7158809cf4f3c");
		byte[] vector = UsmVectors.Hex("000102030405060708090a0b0c0d0e0f");
		byte[] plain = UsmVectors.Hex(
			"6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e5130c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710")[..length];
		byte[] cipher = UsmVectors.Hex(
			"3b3fd92eb72dad20333449f8e83cfb4ac8a64537a0b3a93fcde3cdad9f1ce58b26751f67a3cbb140b1808cf187a4f4dfc04b05357c5d1c0eeac4c66f9ff7f2e6")[..length];

		Assert.Equal(cipher, AgentUsmCrypto.Cfb(key, vector, plain, encrypt: true));
		Assert.Equal(plain, AgentUsmCrypto.Cfb(key, vector, cipher, encrypt: false));
	}

	[Theory]
	[InlineData(UsmVectors.DISCOVERY)]
	[InlineData(UsmVectors.AUTH_ZEROED)]
	[InlineData(UsmVectors.AUTH_PRIV)]
	public void Message_ReadAndWritten_IsUnchanged(string vector) => Assert.Equal(UsmVectors.Hex(vector), AgentV3Message.Read(UsmVectors.Hex(vector)).Encode());

	[Fact]
	public void Answer_ADiscovery_ReportsTheEngine()
	{
		AgentV3Message report = Reply(Engine(new ManualTimeProvider()), UsmVectors.Hex(UsmVectors.DISCOVERY));

		Assert.Equal(((byte)0, 1L, 0L, 0L), (report.Flags, report.MessageId, report.Boots, report.Time));
		Assert.Equal(EngineId, report.EngineId);
		Assert.Empty(report.UserName);
		Assert.Equal(("1.3.6.1.6.3.15.1.1.4.0", 1), ReadReport(report));
	}

	[Fact]
	public void Answer_ARequestThatIsNotReportable_SendsNoReport()
	{
		AgentV3Message discovery = AgentV3Message.Read(UsmVectors.Hex(UsmVectors.DISCOVERY)) with { Flags = 0 };

		Assert.Null(Engine(new ManualTimeProvider()).Answer(discovery.Encode()));
	}

	// The authenticated vector messages with their codes put in: HMAC-SHA-96, HMAC-MD5-96 and HMAC-SHA-256 cut to 24 octets.
	[Theory]
	[InlineData(nameof(AgentAuthProtocol.Sha1), UsmVectors.AUTH_ZEROED, "1b3069bb168d4692f51cf151")]
	[InlineData(nameof(AgentAuthProtocol.Md5), UsmVectors.AUTH_ZEROED, "683de7872e04d43a068d1bbf")]
	[InlineData(nameof(AgentAuthProtocol.Sha256), UsmVectors.SHA256_ZEROED, "9500b21725c3c1b2b719c9925febf4922f314cc530e1bfc8")]
	public void Answer_AnAuthenticatedVector_Responds(string protocol, string zeroed, string mac)
	{
		AgentAuthProtocol authProtocol = Enum.Parse<AgentAuthProtocol>(protocol);
		byte[] request = (AgentV3Message.Read(UsmVectors.Hex(zeroed)) with { Mac = UsmVectors.Hex(mac) }).Encode();

		AgentV3Message reply = Reply(Engine(new ManualTimeProvider(), authProtocol, AgentPrivProtocol.None), request);

		Assert.Equal(AgentV3Message.AUTH, reply.Flags);
		AssertSigned(reply, authProtocol);
		Assert.Equal(RESPONSE, AgentV3Message.ReadScopedPdu(reply.Data).Pdu[0]);
	}

	[Theory]
	[InlineData(nameof(AgentAuthProtocol.Sha384), 32)]
	[InlineData(nameof(AgentAuthProtocol.Sha512), 48)]
	public void Answer_ALongerSha2_CutsItsCode(string protocol, int length)
	{
		AgentAuthProtocol authProtocol = Enum.Parse<AgentAuthProtocol>(protocol);
		byte[] request = Sign(AgentV3Message.Read(UsmVectors.Hex(UsmVectors.AUTH_ZEROED)), authProtocol);

		AgentV3Message reply = Reply(Engine(new ManualTimeProvider(), authProtocol, AgentPrivProtocol.None), request);

		Assert.Equal(length, reply.Mac.Length);
		AssertSigned(reply, authProtocol);
	}

	[Fact]
	public void Answer_TheEncryptedVector_RespondsEncrypted_WithANewSaltEachTime()
	{
		SnmpV3Agent engine = Engine(new ManualTimeProvider());

		AgentV3Message first = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));
		AgentV3Message second = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));

		Assert.Equal(((byte)(AgentV3Message.AUTH | AgentV3Message.PRIV), 2L, 1L, 0L), (first.Flags, first.MessageId, first.Boots, first.Time));
		AssertSigned(first);
		Assert.NotEqual(first.Salt, second.Salt);
		byte[] pdu = AgentV3Message.ReadScopedPdu(Decrypt(first, AgentPrivProtocol.Aes128)).Pdu;
		Assert.Equal(RESPONSE, pdu[0]);
		Assert.True(pdu.AsSpan().IndexOf("agent"u8) >= 0);
	}

	[Fact]
	public void Answer_TheDesVector_RespondsEncrypted()
	{
		byte[] key = UsmVectors.Hex(UsmVectors.SHA_NEW)[..16];
		try
		{
			_ = AgentUsmCrypto.Crypt(AgentPrivProtocol.Des, key, 1, 0, new byte[8], new byte[8], encrypt: true);
		}
		catch (CryptographicException)
		{
			Assert.Skip("The platform offers no DES.");
		}

		byte[] request = Sign(AgentV3Message.Read(UsmVectors.Hex(UsmVectors.AUTH_PRIV)) with
		{
			Salt = UsmVectors.Hex("0000000100000002"),
			Data = MiniBer.OctetString(UsmVectors.Hex(UsmVectors.DES_CIPHER)),
		});

		AgentV3Message reply = Reply(Engine(new ManualTimeProvider(), privProtocol: AgentPrivProtocol.Des), request);

		Assert.Equal(AgentV3Message.AUTH | AgentV3Message.PRIV, reply.Flags);
		Assert.Equal(UsmVectors.Hex("00000001"), reply.Salt[..4]);
		Assert.Equal(RESPONSE, AgentV3Message.ReadScopedPdu(Decrypt(reply, AgentPrivProtocol.Des), padding: 7).Pdu[0]);
	}

	// The request says time 2: 150 seconds from the engine is the edge.
	[Theory]
	[InlineData(152, true)]
	[InlineData(153, false)]
	public void Answer_KeepsTheTimeWindow(int seconds, bool accepted)
	{
		ManualTimeProvider time = new();
		SnmpV3Agent engine = Engine(time);
		time.Advance(TimeSpan.FromSeconds(seconds));

		AgentV3Message reply = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));

		Assert.Equal(accepted ? AgentV3Message.AUTH | AgentV3Message.PRIV : AgentV3Message.AUTH, reply.Flags);
		Assert.Equal((1, seconds), (reply.Boots, reply.Time));
		if (!accepted)
		{
			AssertSigned(reply);
			Assert.Equal(("1.3.6.1.6.3.15.1.1.2.0", 0), ReadReport(reply));
		}
	}

	[Fact]
	public void Reboot_PutsTheNextRequestOutOfTheWindow()
	{
		ManualTimeProvider time = new();
		SnmpV3Agent engine = Engine(time);
		time.Advance(TimeSpan.FromSeconds(60));

		engine.Reboot();
		AgentV3Message reply = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));

		Assert.Equal((2, 0), (reply.Boots, reply.Time));
		Assert.Equal(("1.3.6.1.6.3.15.1.1.2.0", 0), ReadReport(reply));
	}

	[Theory]
	[InlineData(nameof(AgentReport.UnsupportedSecurityLevel), 1, 0)]
	[InlineData(nameof(AgentReport.NotInTimeWindow), 2, AgentV3Message.AUTH)]
	[InlineData(nameof(AgentReport.UnknownUserName), 3, 0)]
	[InlineData(nameof(AgentReport.UnknownEngineId), 4, 0)]
	[InlineData(nameof(AgentReport.WrongDigest), 5, 0)]
	[InlineData(nameof(AgentReport.DecryptionError), 6, 0)]
	[InlineData(nameof(AgentReport.UnknownCounter), 99, 0)]
	public void RejectNext_ReportsOnce(string report, int arc, int flags)
	{
		SnmpV3Agent engine = Engine(new ManualTimeProvider());
		engine.RejectNext(Enum.Parse<AgentReport>(report));

		AgentV3Message rejected = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));
		AgentV3Message answered = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));

		Assert.Equal(flags, rejected.Flags);
		Assert.Equal(($"1.3.6.1.6.3.15.1.1.{arc}.0", 0), ReadReport(rejected));
		Assert.Equal(AgentV3Message.AUTH | AgentV3Message.PRIV, answered.Flags);
	}

	[Fact]
	public void Answer_AnUnknownUser_ReportsIt()
	{
		byte[] request = Sign(AgentV3Message.Read(UsmVectors.Hex(UsmVectors.AUTH_ZEROED)) with { UserName = "nobody"u8.ToArray() });

		Assert.Equal(("1.3.6.1.6.3.15.1.1.3.0", 1), ReadReport(Reply(Engine(new ManualTimeProvider()), request)));
	}

	[Fact]
	public void Answer_ALevelTheUserLacks_ReportsIt()
	{
		SnmpV3Agent engine = Engine(new ManualTimeProvider(), privProtocol: AgentPrivProtocol.None);

		Assert.Equal(("1.3.6.1.6.3.15.1.1.1.0", 0), ReadReport(Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV))));
	}

	[Fact]
	public void Answer_AChangedOctet_ReportsAWrongDigest()
	{
		byte[] request = UsmVectors.Hex(UsmVectors.AUTH_PRIV);
		request[^1] ^= 0x01;

		Assert.Equal(("1.3.6.1.6.3.15.1.1.5.0", 0), ReadReport(Reply(Engine(new ManualTimeProvider()), request)));
	}

	[Fact]
	public void Answer_PrivacyParametersOfAnotherLength_ReportsADecryptionError()
	{
		byte[] request = Sign(AgentV3Message.Read(UsmVectors.Hex(UsmVectors.AUTH_PRIV)) with { Salt = new byte[7] });

		Assert.Equal(("1.3.6.1.6.3.15.1.1.6.0", 0), ReadReport(Reply(Engine(new ManualTimeProvider()), request)));
	}

	[Fact]
	public void TamperNext_SpoilsTheCodeOfOneReply()
	{
		SnmpV3Agent engine = Engine(new ManualTimeProvider());
		engine.TamperNext();

		AgentV3Message tampered = Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV));

		Assert.NotEqual(tampered.Encode(), Sign(tampered));
		AssertSigned(Reply(engine, UsmVectors.Hex(UsmVectors.AUTH_PRIV)));
	}

	[Fact]
	public async Task Engine_AsTheResponder_AnswersADiscoveryOverTheSocket()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Engine(new ManualTimeProvider()).Answer);
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, UsmVectors.Hex(UsmVectors.DISCOVERY));
		(byte[] data, _) = await ReceiveAsync(client);

		// Assert
		Assert.Equal("1.3.6.1.6.3.15.1.1.4.0", ReadReport(AgentV3Message.Read(data)).Counter);
	}
}
