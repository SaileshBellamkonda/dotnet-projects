// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>Extension negotiation of RFC 8308 sections 2 and 3.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionInfoTests
{
	private const string SIGNATURE_LIST = "server-sig-algs";

	[Theory]
	[InlineData(true, "ext-info-s", "ext-info-c")]
	[InlineData(false, "ext-info-c", "ext-info-s")]
	[Trait("Case", "TC-TRANSPORT-060")]
	public async Task FirstKexInit_HoldsTheIndicatorOfItsRole(bool sutIsServer, string own, string other)
	{
		await using PeerSession session = new();
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();

		SshKeyExchangeInit init = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		Assert.Contains(own, init.KeyExchangeAlgorithms);
		Assert.DoesNotContain(other, init.KeyExchangeAlgorithms);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-061")]
	public async Task IndicatorInALaterKexInit_IsIgnored()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.RekeyAsync(sutIsServer: true, PeerKexInit.With("ext-info-c"));
		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token);

		await session.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
	}

	[Theory]
	[InlineData(true, "ext-info-s")]
	[InlineData(false, "ext-info-c")]
	[Trait("Case", "TC-TRANSPORT-062")]
	public async Task IndicatorAsTheOnlyMethod_FailsTheExchange(bool sutIsServer, string indicator)
	{
		await using PeerSession session = new();
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = [indicator] });

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	[Trait("Case", "TC-TRANSPORT-063")]
	public async Task ExtensionInfo_IsAcceptedAndOptional(int extensions)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));

		if (extensions > 0)
		{
			await session.SendAsync(ExtensionInfo(("a@goldbull.test", "1"), ("b@goldbull.test", "2")));
		}

		await ServiceAsync(session, transport);

		Assert.Equal(extensions, transport.PeerExtensions.Count);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-064")]
	public async Task ClientExtensionInfo_FollowsItsFirstNewKeys()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Extensions = [new ToyExtension()];
		await using SshTransport transport = await session.ConnectClientAsync(options, PeerKexInit.With("ext-info-s"));

		await session.ExpectAsync(SshMessageNumbers.EXT_INFO);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-TRANSPORT-065")]
	public async Task ServerExtensionInfo_IsAcceptedInBothPositions(bool afterNewKeys, bool beforeSuccess)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		byte[] info = ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256"));

		if (afterNewKeys)
		{
			await session.SendAsync(info);
		}

		await ServiceAsync(session, transport);

		if (beforeSuccess)
		{
			await session.SendAsync(info);
		}

		await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await transport.ReceiveAsync(session.Token)).Number);
		Assert.Equal(afterNewKeys || beforeSuccess, transport.PeerExtensions.ContainsKey(SIGNATURE_LIST));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TRANSPORT-065")]
	public async Task ExtensionInfo_AfterAnotherPacketFollowsNewKeys_IsAProtocolError(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer
			? await session.ConnectServerAsync(init: PeerKexInit.With("ext-info-c"))
			: await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		await session.SendAsync(SshTransportMessages.Ignore([]));
		await session.SendAsync(ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256")));

		// A client would take it as the one before the success, so something else follows.
		if (!sutIsServer)
		{
			await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		}
		else
		{
			// The server has information of its own to send, which comes before what it says to this.
			await session.ExpectAsync(SshMessageNumbers.EXT_INFO);
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-065")]
	public async Task ServerExtensionInfo_WithAPacketBeforeTheSuccess_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		await ServiceAsync(session, transport);

		await session.SendAsync(ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256")));

		// One write, because the transport closes as soon as it has the packet that stands before the success.
		byte[] between = new PeerPacketFrame { Payload = SshTransportMessages.Ignore([]) }.ToArray();
		byte[] success = new PeerPacketFrame { Payload = new byte[] { SshMessageNumbers.USERAUTH_SUCCESS } }.ToArray();
		await session.Peer.SendBytesAsync((byte[])[.. between, .. success], session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-066")]
	public async Task SecondServerExtensionInfo_ReplacesTheFirst()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		await session.SendAsync(ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256")));
		await ServiceAsync(session, transport);
		await session.SendAsync(ExtensionInfo(("a@goldbull.test", "1")));
		await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);
		await transport.ReceiveAsync(session.Token);

		Assert.False(transport.PeerExtensions.ContainsKey(SIGNATURE_LIST));
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-067")]
	public async Task ExtensionInfo_WithoutAnIndicator_IsAProtocolError()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.ExtensionNegotiation = false;
		await using SshTransport transport = await session.ConnectServerAsync(options, PeerKexInit.With("ext-info-c"));
		await session.SendAsync(ExtensionInfo());

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-067")]
	public async Task ExtensionInfo_DuringALaterExchange_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.ExchangeKexInitAsync();
		await session.SendAsync(ExtensionInfo());

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	// RFC 8308 section 2.4: a server's later message stands right before the success and nowhere else.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-067")]
	public async Task ExtensionInfo_BeforeAnotherReply_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		await ServiceAsync(session, transport);
		await session.SendAsync(ExtensionInfo());
		await session.SendAsync([SshMessageNumbers.USERAUTH_FAILURE, 0, 0, 0, 0, 0]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TRANSPORT-068")]
	public void UnknownExtensions_AreIgnored(bool knownFirst)
	{
		(string, byte[]) known = (SIGNATURE_LIST, "rsa-sha2-256"u8.ToArray());
		(string, byte[])[] unknown = [("empty@goldbull.test", []), ("binary@goldbull.test", [0, 1, 2]), ("text@goldbull.test", [0xff, 0xfe])];

		SshExtensionInfo info = SshExtensionInfo.Parse(BinaryExtensionInfo(knownFirst ? [known, .. unknown] : [.. unknown, known]));

		Assert.Equal(["rsa-sha2-256"], info.ReadServerSignatureAlgorithms());
		Assert.Equal(4, info.Extensions.Count);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-069")]
	public async Task ExtensionInfo_FillingTheLargestPacket_IsAccepted()
	{
		const int VALUE_LENGTH = 262107;
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync(init: PeerKexInit.With("ext-info-s"));
		byte[] info = BinaryExtensionInfo(("x@goldbull.test", new byte[VALUE_LENGTH]));
		Assert.Equal(262144, new PeerPacketFrame { Payload = info }.ToArray().Length);

		await session.SendAsync(info);
		await ServiceAsync(session, transport);

		Assert.Equal(VALUE_LENGTH, transport.PeerExtensions["x@goldbull.test"].Length);
	}

	[Theory]
	[InlineData(0xffffffffu)]
	[InlineData(2u)]
	[Trait("Case", "TC-TRANSPORT-070")]
	public void ImpossibleExtensionCount_IsAProtocolError(uint count)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteByte(SshMessageNumbers.EXT_INFO).WriteUInt32(count);
		byte[] payload = count == 2 ? writer.WriteString("a").WriteString("").ToArray() : writer.WriteRaw(new byte[10]).ToArray();
		long before = GC.GetAllocatedBytesForCurrentThread();

		SshException exception = Assert.Throws<SshException>(() => SshExtensionInfo.Parse(payload));

		Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1024 * 1024);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-071")]
	public void RepeatedExtensionName_KeepsTheFirstValue()
	{
		SshExtensionInfo info = SshExtensionInfo.Parse(ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256"), (SIGNATURE_LIST, "rsa-sha2-512")));

		Assert.Equal(["rsa-sha2-256"], info.ReadServerSignatureAlgorithms());
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-072")]
	public async Task Server_ListsEveryPublicKeyAlgorithmItAccepts()
	{
		await using PeerSession session = new();
		TestRegistry registry = TestRegistry.Default();
		registry.PublicKeyAlgorithms.Add(new ToyPublicKeyAlgorithm("second-sig@goldbull.test"));
		await using SshTransport transport = await session.ConnectServerAsync(PeerSession.ServerOptions(registry), PeerKexInit.With("ext-info-c"));

		PeerDataReader reader = new(await session.ExpectAsync(SshMessageNumbers.EXT_INFO));
		reader.ReadByte();
		Dictionary<string, string> extensions = [];

		for (uint count = reader.ReadUInt32(); count > 0; count--)
		{
			extensions[reader.ReadText()] = reader.ReadText();
		}

		Assert.Equal(registry.PublicKeyAlgorithms.Names.Order(StringComparer.Ordinal), extensions[SIGNATURE_LIST].Split(',').Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData(null, new[] { "ecdsa-sha2-nistp256", "rsa-sha2-256" })]
	[InlineData("rsa-sha2-256", new[] { "rsa-sha2-256", "ecdsa-sha2-nistp256" })]
	[Trait("Case", "TC-TRANSPORT-073")]
	public void SignatureAlgorithms_AreOrderedWithoutAssumptions(string? listed, string[] expected)
	{
		IReadOnlyList<string> order = SshExtensionInfo.OrderSignatureAlgorithms(["ecdsa-sha2-nistp256", "rsa-sha2-256"], listed is null ? null : [listed]);

		Assert.Equal(expected, order);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-074")]
	public async Task ClientSignatureList_IsIgnored()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With("ext-info-c"));
		await session.ExpectAsync(SshMessageNumbers.EXT_INFO);
		await session.SendAsync(ExtensionInfo((SIGNATURE_LIST, "rsa-sha2-256")));
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-075")]
	public async Task LateClientExtensionInfo_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With("ext-info-c"));
		await session.ExpectAsync(SshMessageNumbers.EXT_INFO);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await session.SendAsync(ExtensionInfo());

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	private static async Task ServiceAsync(PeerSession session, SshTransport transport)
	{
		ValueTask requested = transport.RequestServiceAsync("ssh-userauth", session.Token);
		await session.ExpectAsync(SshMessageNumbers.SERVICE_REQUEST);
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_ACCEPT).WriteString("ssh-userauth").ToArray());
		await requested;
	}

	private static byte[] ExtensionInfo(params (string Name, string Value)[] extensions) =>
		BinaryExtensionInfo([.. extensions.Select(static extension => (extension.Name, Encoding.UTF8.GetBytes(extension.Value)))]);

	private static byte[] BinaryExtensionInfo(params (string Name, byte[] Value)[] extensions)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteByte(SshMessageNumbers.EXT_INFO).WriteUInt32((uint)extensions.Length);

		foreach ((string name, byte[] value) in extensions)
		{
			writer.WriteString(name).WriteString(value);
		}

		return writer.ToArray();
	}

	private sealed class ToyExtension : ISshExtension
	{
		public string Name => "toy@goldbull.test";

		public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "1"u8.ToArray();
	}
}
