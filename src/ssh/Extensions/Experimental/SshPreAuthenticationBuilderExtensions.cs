// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// Turns pre-authentication on: a shared secret is proved in the identification lines before any SSH message.
/// Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// A server sends a new challenge in the comment of its line, and closes the connection without an SSH message when the
/// comment of the client does not answer it. Failures count against the address. A client waits for the server's line
/// before it sends its own.
/// </para>
/// <para>
/// Specification: draft-gutmann-ssh-preauth-06 sections 2.1, 3 and 7.
/// </para>
/// </remarks>
public static class SshPreAuthenticationBuilderExtensions
{
	/// <summary>Requires the proof on a server, or gives it on a client.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Sets the secret.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static TBuilder UsePreAuthentication<TBuilder>(this TBuilder builder, string owner, Action<SshPreAuthenticationOptions> configure)
		where TBuilder : ISshBuilder => throw new NotImplementedException();
}
