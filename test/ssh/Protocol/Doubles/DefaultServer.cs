// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A server with the algorithms of a registration, and a peer that fails one negotiation.</summary>
internal static class DefaultServer
{
	/// <summary>Builds a registration.</summary>
	public static ServiceProvider Host(Action<ISshAlgorithmsBuilder>? configure = null)
	{
		ServiceCollection services = new();

		if (configure is null)
		{
			services.AddSsh();
		}
		else
		{
			services.AddSsh().ConfigureAlgorithms(configure);
		}

		return services.BuildServiceProvider();
	}

	/// <summary>Gets the KEXINIT of a peer whose lists all hold a modern algorithm.</summary>
	public static PeerKexInit Init() => new()
	{
		KeyExchange = [SshKeyExchangeNames.ECDH_SHA2_NISTP256],
		HostKey = [EcdsaHostKey.ALGORITHM],
		CipherClientToServer = [SshCipherNames.AES128_CTR],
		CipherServerToClient = [SshCipherNames.AES128_CTR],
		MacClientToServer = [SshMacNames.HMAC_SHA2_256],
		MacServerToClient = [SshMacNames.HMAC_SHA2_256],
	};

	/// <summary>
	/// A server with the registry refuses the peer: it disconnects with KEY_EXCHANGE_FAILED, sends nothing after that and
	/// reports the category that had nothing in common.
	/// </summary>
	public static async Task AssertRefusesAsync(ISshRegistry registry, PeerKexInit init, SshAlgorithmCategory category)
	{
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry = registry;
		options.HostKeys = [hostKey];
		Task<SshTransport> transport = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);

		PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, disconnect.ReadUInt32());
		Assert.NotEmpty(disconnect.ReadText());
		Assert.Empty(await session.Peer.ReadToEndAsync(session.Token));
		SshNegotiationException exception = await Assert.ThrowsAsync<SshNegotiationException>(() => transport);
		Assert.Equal(category, exception.Category);
	}
}
