// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// Turns KEM authentication on for a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// The server asks its public key verifier whether a key may authenticate the user, before it encapsulates and again
/// when the response arrives. A client needs no verb: it puts a <see cref="SshKemAuthenticationMethod"/> into its
/// credentials.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 and 4.2.
/// </para>
/// </remarks>
public static class SshKemAuthenticationBuilderExtensions
{
	/// <summary>Adds the <c>publickey-kem</c> method.</summary>
	/// <typeparam name="TBuilder">A server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Changes the bounds.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder AddKemAuthentication<TBuilder>(this TBuilder builder, string owner, Action<SshKemAuthenticationOptions>? configure = null)
		where TBuilder : ISshBuilder => throw new NotImplementedException();
}
