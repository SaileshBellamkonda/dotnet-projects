// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// Restricts a client or a server to the CNSA 2.0 algorithm set of its draft.
/// </summary>
/// <remarks>
/// <para>
/// Only <c>mlkem1024-sha384</c>, <c>ssh-mldsa-87</c> and AES-256 in GCM are negotiated, compression is <c>none</c>, a
/// host key is never taken on first use, and a user authenticates with a public key or a password. The start fails when
/// the platform lacks ML-KEM or ML-DSA. This is not the RFC 9212 profile, and the draft has no consensus.
/// </para>
/// <para>
/// Specification: draft-becker-cnsa2-ssh-profile-08 sections 4.1, 5, 6 and 8.
/// </para>
/// </remarks>
public static class SshCnsa2BuilderExtensions
{
	/// <summary>Turns the profile on. It also adds the algorithms it needs.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder UseCnsa2Profile<TBuilder>(this TBuilder builder, string owner)
		where TBuilder : ISshBuilder => throw new NotImplementedException();
}
