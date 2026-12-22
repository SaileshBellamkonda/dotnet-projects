// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// Chooses the algorithms from the two SSH_MSG_KEXINIT messages.
/// </summary>
/// <remarks>
/// <para>
/// The client's order decides. The registry says what a method needs of the host key and what a host key algorithm can
/// do. Names the registry does not hold, the markers included, are never chosen.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1; RFC 8308 section 2.2.
/// </para>
/// </remarks>
public static class SshNegotiator
{
	/// <summary>Chooses the algorithms.</summary>
	/// <param name="client">The client's message.</param>
	/// <param name="server">The server's message.</param>
	/// <param name="registry">The algorithms of this side.</param>
	/// <returns>The choice.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="SshNegotiationException">
	/// Thrown with <see cref="SshDisconnectReason.KeyExchangeFailed"/> when a category has no common entry.
	/// </exception>
	public static SshNegotiationResult Negotiate(SshKeyExchangeInit client, SshKeyExchangeInit server, ISshRegistry registry) => throw new NotImplementedException();
}
