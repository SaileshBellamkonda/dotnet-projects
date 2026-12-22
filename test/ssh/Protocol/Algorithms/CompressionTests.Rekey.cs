// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH003 // Delayed zlib is what is tested.

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Algorithms;

// Late compression and key exchanges that meet it (RFC 8308 section 3.2.1,
// draft-miller-secsh-compression-delayed-00 section 3).
public sealed partial class CompressionTests
{
	// The client's NEWKEYS may or may not be compressed if the success overtakes it, so the success waits.
	[Fact]
	[Trait("Case", "TC-COMPRESSION-014")]
	public async Task SuccessDuringARekey_WaitsForItsEnd()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Delayed, DELAYED);
		await session.ExchangeKexInitAsync(Init(DELAYED, DELAYED));
		Task success = transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token).AsTask();
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.False(next.IsCompleted);

		await session.SendAsync([SshMessageNumbers.NEWKEYS]);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await next)[0]);
		await success;
		session.StartDecompressing();
		session.StartCompressing();
		await RoundTripAsync(session, transport, Data(1, 500));
		Assert.True(session.LastWirePayload.Length < 100);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-023")]
	public async Task RequestedRekey_WaitsForTheTrigger()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer: true, ZLIB, ZLIB);
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.False(next.IsCompleted);

		await session.SendAsync([SshMessageNumbers.USERAUTH_REQUEST]);
		await transport.ReceiveAsync(session.Token);
		await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await next)[0]);
		session.StartDecompressing();
		await session.ExpectAsync(SshMessageNumbers.KEXINIT);
	}
}
