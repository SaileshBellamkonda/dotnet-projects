// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <content>A guess of the client under test that turns out wrong.</content>
public sealed partial class NegotiationTests
{
	// The server drops the guess in each case, so the client sends the packet of the negotiated method after it. The server
	// lacks the guessed method (0), prefers another method (1) or prefers another host key algorithm (2).
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[Trait("Case", "TC-NEG-017")]
	[Trait("Case", "TC-NEG-018")]
	[InlineData(2)]
	public async Task WrongGuessOfTheClient_IsFollowedByTheRightPacket(int difference)
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.SendGuessedKeyExchange = true;
		PeerKexInit init = new();

		if (difference == 0)
		{
			options.Registry.KeyExchanges.Insert(0, new ToyKeyExchange(A));
		}
		else if (difference == 1)
		{
			init = new PeerKexInit { KeyExchange = [A, TestRegistry.KEY_EXCHANGE] };
		}
		else
		{
			init = new PeerKexInit { HostKey = [A, TestRegistry.HOST_KEY] };
		}

		Task<SshTransport> transport = session.StartClient(options);
		await session.ExchangeIdentificationAsync();
		await session.ReadKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(init.ToPayload());
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(PeerSession.ServerMessage());
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await using SshTransport connected = await transport;

		Assert.Equal(TestRegistry.KEY_EXCHANGE, connected.Algorithms?.KeyExchange);
	}
}
