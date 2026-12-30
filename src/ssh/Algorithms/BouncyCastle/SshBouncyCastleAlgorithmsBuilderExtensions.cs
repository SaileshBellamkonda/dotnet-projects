// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// Adds the algorithms of this package to a client or a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// The algorithms are offered after those already there, so the built-in methods are preferred.
/// </para>
/// <para>
/// Specification: RFC 4253 section 8; RFC 4419 section 4; RFC 8268 section 3; RFC 8709 section 3; RFC 8731 section 3; RFC 9142 sections 3 and 4.
/// </para>
/// </remarks>
public static class SshBouncyCastleAlgorithmsBuilderExtensions
{
	/// <summary>
	/// Adds <c>curve25519-sha256</c> under both its names, the Diffie-Hellman methods with SHA-2 (groups 16, 18 and 14,
	/// and group exchange) and the <c>ssh-ed25519</c> key type and signature algorithm.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddBouncyCastleAlgorithms(this ISshAlgorithmsBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return scope
			.AddKeyExchange(owner, SshCurve25519KeyExchange.Registered)
			.AddKeyExchange(owner, SshCurve25519KeyExchange.Earlier)
			.AddKeyExchange(owner, SshDiffieHellmanKeyExchange.Group16Sha512)
			.AddKeyExchange(owner, SshDiffieHellmanKeyExchange.Group18Sha512)
			.AddKeyExchange(owner, SshDiffieHellmanGroupExchange.Sha256)
			.AddKeyExchange(owner, SshDiffieHellmanKeyExchange.Group14Sha256)
			.AddKeyType(owner, new SshEd25519KeyType())
			.AddPublicKeyAlgorithm(owner, new SshEd25519PublicKeyAlgorithm());
	}

	/// <summary>
	/// Adds <c>diffie-hellman-group14-sha1</c>, <c>diffie-hellman-group-exchange-sha1</c> and
	/// <c>diffie-hellman-group1-sha1</c>, for peers that have nothing else.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// These methods are weak: SHA-1 gives 80 bits of security at most, and group 1 has 1024 bits. They are offered after
	/// every other key exchange method, what is added after this call included.
	/// </para>
	/// <para>
	/// Specification: RFC 4253 section 8; RFC 4419 section 4.1; RFC 9142 sections 3 and 4.
	/// </para>
	/// </remarks>
	public static ISshAlgorithmsBuilder AddBouncyCastleSha1KeyExchanges(this ISshAlgorithmsBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return scope
			.AddKeyExchange(owner, SshDiffieHellmanKeyExchange.Group14Sha1)
			.AddKeyExchange(owner, SshDiffieHellmanGroupExchange.Sha1)
			.AddKeyExchange(owner, SshDiffieHellmanKeyExchange.Group1Sha1)
			.UpdateAlgorithmOrder(owner, SshAlgorithmCategory.KeyExchange, Sha1Last);
	}

	// The order is applied after every registration, so what is added after this call ranks above SHA-1 too.
	private static IReadOnlyList<string> Sha1Last(IReadOnlyList<string> names) => [.. names.OrderBy(static name =>
		name is SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP14_SHA1
			or SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP_EXCHANGE_SHA1
			or SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP1_SHA1)];
}
