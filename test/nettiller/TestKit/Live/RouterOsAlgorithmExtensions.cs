// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Features;

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The SSH algorithms a RouterOS lab node needs. RouterOS 7.23.8 offers curve25519 and finite-field Diffie-Hellman for the key exchange and no ECDH on a NIST curve, and the SSH client builds in
/// neither, so a lab client adds the BouncyCastle package the way an application does. Its host keys (<c>rsa-sha2-256</c>), ciphers and MACs need nothing added.
/// </summary>
internal static class RouterOsAlgorithmExtensions
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string OWNER = "NetTiller.TestKit";

	/// <summary>Adds the algorithms to a credential domain of NetTiller when its device type is RouterOS; does nothing for another platform, which has to connect without them.</summary>
	/// <param name="builder">The NetTiller builder of the domain.</param>
	/// <param name="deviceType">The device type of the domain.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static INetTillerBuilder AddRouterOsAlgorithms(this INetTillerBuilder builder, string? deviceType)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return string.Equals(deviceType, DEVICE_TYPE, StringComparison.Ordinal) ? builder.UpdateSshClient(static ssh => ssh.AddRouterOsAlgorithms()) : builder;
	}

	/// <summary>Adds the algorithms to an SSH client.</summary>
	/// <param name="builder">The builder of the client.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static ISshClientBuilder AddRouterOsAlgorithms(this ISshClientBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.ConfigureAlgorithms(static algorithms => algorithms.AddBouncyCastleAlgorithms(OWNER));
	}
}
