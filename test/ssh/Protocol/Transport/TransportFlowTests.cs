// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>Reading goes on while writing waits, so that two sides that both write cannot stop each other.</summary>
/// <remarks>Specification: RFC 4253 sections 6, 7.1, 9 and 11.4; RFC 4252 section 5.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportFlowTests
{
	private const int KIB = 1024;
	private const int MESSAGES = 200;

	// A message number no layer knows: its receiver answers UNIMPLEMENTED from the flow that reads.
	private const byte UNKNOWN = 192;

	// The peer reads nothing until the transport has delivered what came after the message that needs an answer.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-059")]
	public async Task UnknownMessage_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await AuthenticateServerAsync(session, transport);
		Task sending = StartStuckSendAsync(session, transport);

		await session.SendAsync([UNKNOWN]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await session.ExpectUnimplementedAsync();
		await sending;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task AuthenticationSuccess_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync();
		Task sending = StartStuckSendAsync(session, transport);

		await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await transport.ReceiveAsync(session.Token)).Number);
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await sending;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task KeyExchange_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await AuthenticateServerAsync(session, transport);
		Task sending = StartStuckSendAsync(session, transport);

		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await session.ReadKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await sending;
	}

	// Both send their first KEXINIT before they read anything, into pipes that hold less than one.
	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task Handshake_OverPipesSmallerThanItsMessages_Completes()
	{
		await using PeerSession session = new();
		session.SutEnd.Outgoing.Capacity = 64;
		session.PeerEnd.Outgoing.Capacity = 64;

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(session.SutEnd, PeerSession.ClientOptions(), session.Token);
		await using SshTransport server = await accepting;

		Assert.False(client.Closed.IsCompleted);
		Assert.False(server.Closed.IsCompleted);
	}

	// Data both ways, messages that are answered with UNIMPLEMENTED and key exchanges, all over small pipes.
	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task BothSides_KeepSendingAndAnswering_UnderLoad()
	{
		await using PeerSession session = new();
		session.SutEnd.Outgoing.Capacity = 4 * KIB;
		session.PeerEnd.Outgoing.Capacity = 4 * KIB;
		SshClientTransportOptions clientOptions = PeerSession.ClientOptions();
		SshServerTransportOptions serverOptions = PeerSession.ServerOptions();

		foreach (SshLimits limits in (SshLimits[])[clientOptions.Limits, serverOptions.Limits])
		{
			limits.ReExchangeDataLimit = 256 * KIB;
			limits.MaximumPeerReExchangesPerMinute = 1000;
		}

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, serverOptions, session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(session.SutEnd, clientOptions, session.Token);
		await using SshTransport server = await accepting;
		await server.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
		await client.ReceiveAsync(session.Token);

		await Task.WhenAll(
			SendMixedAsync(client, session.Token),
			SendMixedAsync(server, session.Token),
			ReceiveNumberedAsync(client, session.Token),
			ReceiveNumberedAsync(server, session.Token));

		Assert.False(client.Closed.IsCompleted);
		Assert.False(server.Closed.IsCompleted);
	}

	private static async Task AuthenticateServerAsync(PeerSession session, SshTransport transport)
	{
		await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
	}

	private static Task StartStuckSendAsync(PeerSession session, SshTransport transport)
	{
		session.SutEnd.Outgoing.Capacity = KIB;
		Task sending = transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[16 * KIB]), session.Token).AsTask();
		Assert.False(sending.IsCompleted);

		return sending;
	}

	private static async Task SendMixedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		byte[] body = new byte[16 * KIB];

		for (int number = 0; number < MESSAGES; number++)
		{
			BinaryPrimitives.WriteInt32BigEndian(body, number);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, body), cancellationToken);

			if (number % 4 == 0)
			{
				await transport.SendAsync(new SshMessage(UNKNOWN, default), cancellationToken);
			}
		}
	}

	private static async Task ReceiveNumberedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		for (int number = 0; number < MESSAGES; number++)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			Assert.Equal(number, BinaryPrimitives.ReadInt32BigEndian(message.Body.Span));
		}
	}
}
