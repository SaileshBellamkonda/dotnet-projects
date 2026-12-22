// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>
/// Restricts a client or a server to the Commercial National Security Algorithm profile.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9212 sections 5, 6, 7 and 9.
/// </para>
/// </remarks>
public static class SshCnsaBuilderExtensions
{
	/// <summary>Applies the profile.</summary>
	/// <typeparam name="TBuilder">The builder of a client, a server or both.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that applies it.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// Of what the libraries hold, these stay: <c>ecdh-sha2-nistp384</c>; <c>ecdsa-sha2-nistp384</c> and
	/// <c>rsa-sha2-512</c> with RSA keys of 3072 or 4096 bits; and <c>AEAD_AES_256_GCM</c> as cipher and MAC.
	/// </para>
	/// <para>
	/// An application may add <c>aes256-gcm@openssh.com</c>, which is experimental, and its own
	/// <c>diffie-hellman-group15-sha512</c> or <c>group16-sha512</c>. Any other algorithm it adds, before or after this
	/// call, stops the start of the host with a problem that names it.
	/// </para>
	/// <para>
	/// Users authenticate with <c>publickey</c> or <c>password</c> only and a client sends no <c>none</c> request. A
	/// client refuses an unknown host key, whatever its policy for unknown keys says. A new key exchange that would
	/// change a cipher ends the connection.
	/// </para>
	/// </remarks>
	public static TBuilder UseCnsaProfile<TBuilder>(this TBuilder builder, string owner)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return builder.ConfigureAlgorithms(scope => scope.AddRestriction(owner, new SshCnsaRestriction()));
	}
}
