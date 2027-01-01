// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>The identification exchange of RFC 4253 section 4.2, and the start of the packet protocol.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IdentificationTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TRANSPORT-016")]
	public async Task Identification_IsSentWithCrLf_AndThePeersIsAccepted(bool sutIsServer)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync();
		await session.RunMethodAsync(sutIsServer);

		Assert.StartsWith("SSH-2.0-", session.SutIdentification, StringComparison.Ordinal);
		Assert.Equal("ScriptedPeer_1.0", (await transport).PeerIdentification?.SoftwareVersion);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-017")]
	public async Task Stream_PassesEveryByteUnchanged()
	{
		await using PeerSession session = new();
		byte[] payload = [200, 0x00, 0x0a, 0x0d, 0xff, 0x0d, 0x0a, 0x00];
		SshPacketWriter writer = new(PipeWriter.Create(session.SutEnd.Stream));

		await writer.WriteAsync(payload, session.Token);

		Assert.Equal(payload, await session.Peer.ReadPacketAsync(session.Token));
	}

	[Theory]
	[InlineData(255, true)]
	[InlineData(256, false)]
	[Trait("Case", "TC-TRANSPORT-018")]
	public async Task Identification_IsLimitedTo255Bytes(int length, bool accepted)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		await session.Peer.SendLineAsync("SSH-2.0-" + new string('a', length - 10), session.Token);
		await session.ReadIdentificationAsync();

		if (accepted)
		{
			await session.ExchangeKexInitAsync();
		}
		else
		{
			Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
		}
	}

	[Theory]
	[InlineData("SSH-2.0-peer\0x\r\n")]
	[Trait("Case", "TC-TRANSPORT-019")]
	public Task Identification_WithANullByte_EndsTheConnection(string line) => AssertRefusedAsync(line);

	[Theory]
	[InlineData("SSH-2.0-pe\u0001er\r\n")]
	[InlineData("SSH-2.0-pe\u001ber\r\n")]
	[Trait("Case", "TC-TRANSPORT-020")]
	public Task Identification_WithAControlByte_EndsTheConnection(string line) => AssertRefusedAsync(line);

	[Theory]
	[InlineData("my version")]
	[InlineData("my-version")]
	[InlineData("versión")]
	[InlineData("ver\u0007")]
	[Trait("Case", "TC-TRANSPORT-021")]
	public void OwnSoftwareVersion_WithAForbiddenCharacter_IsRefused(string version) =>
		Assert.ThrowsAny<ArgumentException>(() => new SshIdentification(version));

	[Fact]
	[Trait("Case", "TC-TRANSPORT-021")]
	public async Task OwnIdentification_IsSentWithItsComment()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Identification = new SshIdentification("GoldBull_1", "test build");

		_ = session.StartServer(options);
		await session.ReadIdentificationAsync();

		Assert.Equal("SSH-2.0-GoldBull_1 test build", session.SutIdentification);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-022")]
	public async Task PeerSoftwareVersion_WithAHyphen_IsAccepted()
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.Peer.SendLineAsync("SSH-2.0-peer-1.0", session.Token);
		await session.ReadIdentificationAsync();

		await session.ExchangeKexInitAsync();
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-023")]
	public Task Identification_EndedByABareLineFeed_EndsTheConnection() => AssertRefusedAsync("SSH-2.0-peer\n");

	[Fact]
	[Trait("Case", "TC-TRANSPORT-023")]
	public async Task ServerIdentification_OfVersion20_EndedByABareLineFeed_EndsTheConnection()
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartClient();
		await session.Peer.SendBytesAsync("SSH-2.0-peer\n"u8.ToArray(), session.Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-024")]
	public Task Version199_FromAClient_IsNotSupported() => AssertVersionRefusedAsync("SSH-1.99-peer", sutIsServer: true);

	[Theory]
	[InlineData("SSH-1.99-peer_1.0 old too", "\r\n")]
	[InlineData("SSH-1.99-peer_1.0 old too", "\n")]
	[Trait("Case", "TC-TRANSPORT-077")]
	public async Task Version199_FromAServer_IsTakenAs20_AndHashedAsReceived(string line, string end)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartClient();
		await session.Peer.SendBytesAsync(Encoding.ASCII.GetBytes(line + end), session.Token);
		await session.ReadIdentificationAsync();
		PeerKexInit init = new();
		await session.ExchangeKexInitAsync(init);
		await session.RunMethodAsync(sutIsServer: false);

		SshTransport connected = await transport;

		byte[] fields = new PeerDataWriter()
			.WriteString(session.SutIdentification)
			.WriteString(line)
			.WriteString(session.SutKexInit)
			.WriteString(init.ToPayload())
			.WriteString(ToySigner.Blob(TestRegistry.HOST_KEY, "first"))
			.WriteString(ToyKeyExchange.ClientValue.Span)
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(ToyKeyExchange.SharedSecret.Span)
			.ToArray();
		Assert.Equal(SHA256.HashData(fields), connected.SessionId.ToArray());
		Assert.Equal("1.99", connected.PeerIdentification?.ProtocolVersion);
		Assert.Equal(line, connected.PeerIdentification?.ToString());
	}

	[Theory]
	[InlineData("SSH-1.5-peer")]
	[InlineData("SSH-3.0-peer")]
	[InlineData("SSH-2-peer")]
	[Trait("Case", "TC-TRANSPORT-025")]
	public Task OtherVersions_AreNotSupported(string line) => AssertVersionRefusedAsync(line, sutIsServer: true);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-026")]
	public async Task LinesBeforeTheIdentification_AreReportedToTheClient()
	{
		await using PeerSession session = new();
		ConcurrentQueue<string> lines = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.PreIdentificationLineListener = lines.Enqueue;
		Task<SshTransport> transport = session.StartClient(options);
		await session.Peer.SendLineAsync("hello", session.Token);
		await session.Peer.SendLineAsync("ssh is fine", session.Token);
		await session.Peer.SendLineAsync("SSH-2.0-peer_1.0", session.Token);
		await session.ReadIdentificationAsync();
		await session.ExchangeKexInitAsync();
		await session.RunMethodAsync(sutIsServer: false);

		Assert.Equal("peer_1.0", (await transport).PeerIdentification?.SoftwareVersion);
		Assert.Equal(["hello", "ssh is fine"], lines);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-027")]
	public void PreIdentificationLine_StartingWithSsh_IsRefused()
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.PreIdentificationLines = ["SSH-2.0 is what we speak"];

		Assert.ThrowsAny<ArgumentException>(options.Validate);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-028")]
	public async Task Server_ClosesOnAClientThatSpeaksSomethingElse()
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		await session.Peer.SendLineAsync("GET / HTTP/1.1", session.Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
		await session.ReadIdentificationAsync();
		await session.Peer.ReadToEndAsync(session.Token);
	}

	[Theory]
	[InlineData(1024, 1023, true)]
	[InlineData(1024, 1024, true)]
	[InlineData(1024, 1025, false)]
	[InlineData(2, 2, true)]
	[InlineData(2, 3, false)]
	[Trait("Case", "TC-TRANSPORT-029")]
	public async Task LinesBeforeTheIdentification_AreCapped(int cap, int count, bool accepted)
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Limits = new SshLimits { MaximumIdentificationLines = cap };
		Task<SshTransport> transport = session.StartClient(options);
		await session.Peer.SendBytesAsync(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("x\r\n", count))), session.Token);

		await AssertIdentifiedOrRefusedAsync(session, transport, accepted);
	}

	[Theory]
	[InlineData(8191, true)]
	[InlineData(8192, true)]
	[InlineData(8193, false)]
	[Trait("Case", "TC-TRANSPORT-030")]
	public async Task LineBeforeTheIdentification_IsCapped(int length, bool accepted)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartClient();
		await session.Peer.SendLineAsync(new string('x', length - 2), session.Token);

		await AssertIdentifiedOrRefusedAsync(session, transport, accepted);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-031")]
	public async Task EndlessLine_StopsAtTheCap()
	{
		await using PeerSession session = new();
		session.PeerEnd.Outgoing.Capacity = 16 * 1024;
		Task<SshTransport> transport = session.StartClient();
		byte[] chunk = [.. Enumerable.Repeat((byte)'x', 1024)];
		Task writing = Task.Run(
			async () =>
			{
				while (true)
				{
					await session.Peer.SendBytesAsync(chunk, session.Token);
				}
			},
			session.Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
		await Assert.ThrowsAnyAsync<IOException>(() => writing);
		Assert.True(session.SutEnd.Incoming.BytesRead <= 8192 + 65536);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-032")]
	public async Task PeerText_IsEscapedForLogsAndTerminals()
	{
		const string TEXT = "a\u001b[2Jb\u0007c\u009bd\te\rf\ng\u007f\r\nh";
		await using PeerSession session = new();
		ConcurrentQueue<SshDebugMessage> messages = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.DebugListener = messages.Enqueue;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DEBUG).WriteBoolean(true).WriteString(TEXT).WriteString("").ToArray());
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		SshDebugMessage message = Assert.Single(messages);
		Assert.DoesNotContain(message.LogText, char.IsControl);
		Assert.DoesNotContain(message.TerminalText, static character => char.IsControl(character) && character is not ('\t' or '\n'));
		Assert.Contains('\t', message.TerminalText);
		Assert.Contains(@"e\u000df", message.TerminalText, StringComparison.Ordinal);
		Assert.EndsWith("\nh", message.TerminalText, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-TRANSPORT-033")]
	public async Task PacketProtocol_StartsRightAfterTheLineFeed(bool oneByteAtATime)
	{
		await using PeerSession session = new();

		if (oneByteAtATime)
		{
			session.PeerEnd.Outgoing.SetReadSizes(1);
		}

		Task<SshTransport> transport = session.StartServer();
		byte[] line = Encoding.ASCII.GetBytes(ScriptedPeer.IDENTIFICATION + "\r\n");
		byte[] packet = new PeerPacketFrame { Payload = new PeerKexInit().ToPayload() }.ToArray();
		await session.Peer.SendBytesAsync((byte[])[.. line, .. packet], session.Token);
		await session.ReadIdentificationAsync();
		await session.ReadKexInitAsync();
		await session.Peer.SendPacketAsync(PeerSession.ClientMessage(), session.Token);

		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TRANSPORT-034")]
	public async Task FirstKexInit_IsSentInClear(bool sutIsServer)
	{
		await using PeerSession session = new();
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();

		byte[] payload = await session.Peer.ReadPacketAsync(session.Token);

		Assert.Equal(SshMessageNumbers.KEXINIT, payload[0]);
	}

	private static async Task AssertRefusedAsync(string line)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		byte[] packet = new PeerPacketFrame { Payload = new PeerKexInit().ToPayload() }.ToArray();

		// One write: the connection may close as soon as the line is read, which would fail a second one.
		await session.Peer.SendBytesAsync((byte[])[.. Encoding.UTF8.GetBytes(line), .. packet], session.Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
	}

	private static async Task AssertVersionRefusedAsync(string line, bool sutIsServer)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = sutIsServer ? session.StartServer() : session.StartClient();
		await session.Peer.SendLineAsync(line, session.Token);
		await session.ReadIdentificationAsync();

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolVersionNotSupported);
		Assert.Equal(SshDisconnectReason.ProtocolVersionNotSupported, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
	}

	private static async Task AssertIdentifiedOrRefusedAsync(PeerSession session, Task<SshTransport> transport, bool accepted)
	{
		if (accepted)
		{
			await session.ExchangeIdentificationAsync();
			await session.ExchangeKexInitAsync();
		}
		else
		{
			Assert.Equal(SshDisconnectReason.ProtocolError, (await Assert.ThrowsAnyAsync<SshException>(() => transport)).DisconnectReason);
		}
	}
}
