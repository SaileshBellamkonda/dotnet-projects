// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

// Re-exchanges under load and from a peer that starts many (RFC 4253 section 9).
public sealed partial class RekeyTests
{
	// Two transports whose pipes push back: what waited for the new keys must not be written by the flow that reads.
	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task BothSides_KeepSendingThroughManyRekeys()
	{
		await using PeerSession session = new();

		// Far less than may wait for the new keys, so writing all of that stops until the other side reads.
		session.SutEnd.Outgoing.Capacity = 32 * 1024;
		session.PeerEnd.Outgoing.Capacity = 32 * 1024;
		SshClientTransportOptions clientOptions = PeerSession.ClientOptions();
		SshServerTransportOptions serverOptions = PeerSession.ServerOptions();

		foreach (SshLimits limits in (SshLimits[])[clientOptions.Limits, serverOptions.Limits])
		{
			limits.ReExchangeDataLimit = 1024 * 1024;
			limits.MaximumPeerReExchangesPerMinute = 1000;
		}

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, serverOptions, session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(session.SutEnd, clientOptions, session.Token);
		await using SshTransport server = await accepting;

		await Task.WhenAll(
			SendNumberedAsync(client, session.Token),
			SendNumberedAsync(server, session.Token),
			ReceiveNumberedAsync(client, session.Token),
			ReceiveNumberedAsync(server, session.Token));

		Assert.False(client.Closed.IsCompleted);
		Assert.False(server.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-022")]
	public async Task PeerThatKeepsStartingRekeys_IsDisconnected()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(Limited(static limits => limits.MaximumPeerReExchangesPerMinute = 3));

		for (int exchange = 0; exchange < 3; exchange++)
		{
			await session.RekeyAsync(sutIsServer: true);
		}

		await session.SendAsync(new PeerKexInit().ToPayload());

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
	}

	private static async Task SendNumberedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		byte[] body = new byte[32 * 1024];

		for (int number = 0; number < 300; number++)
		{
			BinaryPrimitives.WriteInt32BigEndian(body, number);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, body), cancellationToken);
		}
	}

	private static async Task ReceiveNumberedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		for (int number = 0; number < 300; number++)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			Assert.Equal(number, BinaryPrimitives.ReadInt32BigEndian(message.Body.Span));
		}
	}
}
