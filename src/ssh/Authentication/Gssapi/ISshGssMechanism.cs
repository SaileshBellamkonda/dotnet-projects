// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// One GSS-API security mechanism, which makes the security contexts of the authentication methods and of key exchange.
/// </summary>
/// <remarks>
/// <para>
/// It serves all connections at once. <see cref="SshKerberosMechanism"/> is the Kerberos V5 mechanism of .NET; another
/// one, or a test double, can be plugged in. SPNEGO is never a mechanism of these libraries.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 2.3, 3.2 and 7.3.
/// </para>
/// </remarks>
public interface ISshGssMechanism
{
	/// <summary>Gets the object identifier of the mechanism.</summary>
	/// <value>
	/// Its DER encoding, tag and length included, as the requests carry it. It does not change.
	/// </value>
	ReadOnlyMemory<byte> Oid { get; }

	/// <summary>Makes the context of a client for one exchange. Integrity is always requested.</summary>
	/// <param name="options">The target and what is requested of the context.</param>
	/// <returns>A new context, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshException">Thrown when the mechanism cannot make a context for the target.</exception>
	ISshGssContext CreateClientContext(SshGssClientContextOptions options);

	/// <summary>Makes the context of a server for one exchange, with the server's default credential.</summary>
	/// <returns>A new context, which the caller disposes.</returns>
	/// <exception cref="SshException">Thrown when the mechanism cannot make a context.</exception>
	ISshGssContext CreateServerContext();
}
