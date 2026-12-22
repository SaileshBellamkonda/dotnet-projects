// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Fuzzing;

// A whole transport with a peer that sends damaged messages, during the handshake and after it. The transport ends for
// such a peer with a protocol error or a lost connection; anything else its parsers threw shows as BY_APPLICATION.
// Specification: RFC 4253 sections 4.2, 6, 7, 10 and 11.
public sealed partial class PacketFuzzTests
{
	private static readonly TimeSpan TransportBudget = TimeSpan.FromSeconds(2);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-004")]
	[Trait("Case", "TC-TRANSPORT-056")]
	public async Task Transport_TakesAnyMessages_AfterTheHandshake() =>
		await FuzzRun.CasesAsync(async fuzz =>
		{
			Random random = fuzz.Random;
			bool server = random.Next(2) == 0;
			await using PeerSession session = new();
			await using SshTransport transport = server ? await session.ConnectServerAsync() : await session.ConnectClientAsync();

			await DamagedAsync(async () =>
			{
				for (int message = random.Next(1, 8); message > 0; message--)
				{
					byte[] payload = Template(random, server);
					await SendDamagedAsync(session, fuzz, payload);
				}
			});
			await session.Peer.CompleteWritesAsync(session.Token);

			SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
			{
				while (true)
				{
					await transport.ReceiveAsync(session.Token);
				}
			});
			AssertProtocolEnd(end);
		}, TransportBudget);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-004")]
	public async Task Transport_TakesAnyMessages_DuringTheHandshake() =>
		await FuzzRun.CasesAsync(async fuzz =>
		{
			Random random = fuzz.Random;
			bool server = random.Next(2) == 0;
			await using PeerSession session = new();
			Task<SshTransport> connecting = server ? session.StartServer() : session.StartClient();
			byte[] identification = [.. "SSH-2.0-Peer_1.0\r\n"u8];
			int damaged = random.Next(4);

			await DamagedAsync(async () =>
			{
				await session.Peer.SendBytesAsync(fuzz.Record(damaged == 0 ? Mutator.Mutate(random, identification) : identification), session.Token);
				byte[][] exchange =
				[
					new PeerKexInit().ToPayload(),
					server ? PeerSession.ClientMessage() : PeerSession.ServerMessage(),
					[SshMessageNumbers.NEWKEYS],
				];

				for (int step = 0; step < exchange.Length; step++)
				{
					if (step + 1 == damaged || random.Next(8) == 0)
					{
						await SendDamagedAsync(session, fuzz, exchange[step]);
					}
					else
					{
						await session.SendAsync(exchange[step]);
					}
				}
			});
			await session.Peer.CompleteWritesAsync(session.Token);

			try
			{
				await using SshTransport transport = await connecting;
				await transport.Closed.WaitAsync(session.Token);
			}
			catch (SshNegotiationException)
			{
				// The damage left nothing in common.
			}
			catch (SshDisconnectedException exception)
			{
				AssertProtocolEnd(exception);
			}
		}, TransportBudget);

	// The lines before the packet protocol, which only a client is allowed to get more than one of.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-018")]
	[Trait("Case", "TC-TRANSPORT-019")]
	public async Task Identification_TakesAnyLines()
	{
		long passed = 0;
		long refused = 0;

		int cases = await FuzzRun.CasesAsync(async fuzz =>
		{
			Random random = fuzz.Random;
			await using PeerSession session = new();
			Task<SshTransport> connecting = random.Next(2) == 0 ? session.StartServer() : session.StartClient();

			await DamagedAsync(async () => await session.Peer.SendBytesAsync(fuzz.Record(Lines(random)), session.Token));
			await session.Peer.CompleteWritesAsync(session.Token);

			SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
			AssertProtocolEnd(end);

			// A lost connection means the lines passed and the next thing was awaited.
			Interlocked.Increment(ref end.DisconnectReason == SshDisconnectReason.ConnectionLost ? ref passed : ref refused);
		}, TransportBudget);

		// The cases reach both sides of the checks, or they test nothing.
		Assert.True(cases == 1 || (passed > 0 && refused > 0));
	}

	// The transport may hang up while the peer is still sending.
	private static async Task DamagedAsync(Func<Task> send)
	{
		try
		{
			await send();
		}
		catch (Exception exception) when (exception is IOException or InvalidOperationException)
		{
			// Nothing reads any more, which the end of the transport explains.
		}
	}

	private static void AssertProtocolEnd(SshDisconnectedException end)
	{
		if (end.Disconnect is { SentByPeer: true })
		{
			return;
		}

		Assert.NotEqual(SshDisconnectReason.ByApplication, end.DisconnectReason);

		// Besides our own and the carrier's: a text that is not UTF-8 keeps the decoder's exception as its cause, and the
		// reader of the toy key exchange method, a plug-in, throws InvalidDataException.
		for (Exception? cause = end.InnerException; cause is not null; cause = cause.InnerException)
		{
			Assert.True(cause is SshException or IOException or InvalidDataException or System.Text.DecoderFallbackException, $"The transport ended with {cause}");
		}
	}

	// Mostly the payload is damaged and the packet around it is right; now and then the packet itself is.
	private static async Task SendDamagedAsync(PeerSession session, FuzzCase fuzz, byte[] payload)
	{
		Random random = fuzz.Random;

		if (random.Next(5) != 0)
		{
			payload = Mutator.Mutate(random, payload);
		}

		if (payload.Length == 0)
		{
			return;
		}

		if (random.Next(6) == 0)
		{
			await session.Peer.SendBytesAsync(fuzz.Record(Mutator.Mutate(random, new PeerPacketFrame { Payload = payload }.ToArray())), session.Token);
		}
		else
		{
			await session.SendAsync(fuzz.Record(payload));
		}
	}

	private static byte[] Template(Random random, bool server) => random.Next(12) switch
	{
		0 => SshTransportMessages.Ignore(Mutator.Bytes(random, random.Next(30))),
		1 => SshTransportMessages.Debug(random.Next(2) == 0, "debug\u001b", "en"),
		2 => SshTransportMessages.Disconnect(SshDisconnectReason.ByApplication, "bye", "en"),
		3 => server ? SshTransportMessages.ServiceRequest("ssh-userauth") : SshTransportMessages.ServiceAccept("ssh-userauth"),
		4 => new SshExtensionInfo { Extensions = new Dictionary<string, ReadOnlyMemory<byte>> { ["server-sig-algs"] = "a,b"u8.ToArray() } }.ToPayload(),
		5 => new PeerKexInit().ToPayload(),
		6 => [SshMessageNumbers.NEWKEYS],
		7 => SshTransportMessages.Unimplemented((uint)random.Next()),
		8 => SshTransportMessages.NewCompress(),
		9 => server ? PeerSession.ClientMessage() : PeerSession.ServerMessage(),
		10 => [(byte)random.Next(1, 256), .. Mutator.Bytes(random, random.Next(20))],
		_ => [SshMessageNumbers.GLOBAL_REQUEST, 0, 0, 0, 1, (byte)'x', 0],
	};

	private static byte[] Lines(Random random)
	{
		StringBuilder text = new();

		for (int line = random.Next(5) == 0 ? random.Next(1, 30) : 0; line > 0; line--)
		{
			text.Append('b', random.Next(random.Next(20) == 0 ? 9000 : 60)).Append("\r\n");
		}

		text.Append("SSH-2.0-Peer_1.0");

		if (random.Next(2) == 0)
		{
			text.Append(' ').Append('c', random.Next(random.Next(10) == 0 ? 300 : 30));
		}

		byte[] lines = Encoding.ASCII.GetBytes(text.Append("\r\n").ToString());

		return random.Next(4) == 0 ? lines : Mutator.Mutate(random, lines);
	}
}
