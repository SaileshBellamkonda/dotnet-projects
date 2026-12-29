// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.KeyExchange;

// The host key in a later key exchange.
// Specification: RFC 4253 section 9; RFC 4251 sections 4.1 and 9.3.4.
public sealed partial class HostKeyTests
{
	// A verifier that takes every key, as one that stores the first key it sees may, does not let the key change.
	[Fact]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task OtherKeyInAReExchange_IsRefusedAlthoughTheVerifierTakesIt()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await session.RekeyAsync(sutIsServer: false);
		await session.ExchangeKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);

		await session.SendAsync(PeerSession.ServerMessage("second"));

		await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		Assert.Equal(3, verifier.Asked.Count);
		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport.ReceiveAsync(session.Token).AsTask());
		Assert.Contains("another host key", exception.Message, StringComparison.Ordinal);
	}

	// A key of another type is not pinned by the first one: the verifier judges it, and is told that the connection is
	// already open. What it accepts is pinned from then on.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task KeyOfAnotherTypeInAReExchange_IsForTheVerifierToJudge(bool trusted)
	{
		const string OTHER = "other@goldbull.test";
		await using PeerSession session = new();
		RecordingVerifier verifier = new(trusted ? null : ToySigner.Blob(TestRegistry.HOST_KEY, "first"));
		TestRegistry registry = TestRegistry.Default();
		registry.PublicKeyAlgorithms.Add(new ToyPublicKeyAlgorithm(OTHER));
		SshClientTransportOptions options = PeerSession.ClientOptions(registry);
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await ReExchangeAsync(session, OTHER, "first");

		if (!trusted)
		{
			await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		}
		else
		{
			await session.SendAsync([SshMessageNumbers.NEWKEYS]);
			await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
			await ReExchangeAsync(session, OTHER, "second");
			await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		}

		Assert.True(verifier.Asked.ElementAt(1).IsReExchange);
		Assert.Equal(OTHER, verifier.Asked.ElementAt(1).HostKey.KeyType);
		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport.ReceiveAsync(session.Token).AsTask());
		Assert.Contains(trusted ? "another host key" : "not trusted", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Runs a later exchange up to the reply of the server, under an algorithm and with a key of that name.</summary>
	private static async Task ReExchangeAsync(PeerSession session, string algorithm, string identity)
	{
		await session.ExchangeKexInitAsync(new PeerKexInit { HostKey = [algorithm] });
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(ToySigner.Blob(algorithm, identity))
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(new PeerDataWriter().WriteString(algorithm).WriteString("signature").ToArray())
			.ToArray());
	}
}
