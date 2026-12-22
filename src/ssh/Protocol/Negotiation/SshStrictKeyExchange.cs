// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// Whether two first SSH_MSG_KEXINIT messages agree on strict key exchange.
/// </summary>
/// <remarks>
/// <para>
/// Each side adds its marker to the key exchange list of its first message. It is agreed when both sent the standard
/// name of their role, or both the earlier name. Later messages change nothing.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-strict-kex-03 section 3.1.
/// </para>
/// </remarks>
[Experimental("GBSSH002", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/strict-key-exchange.html")]
public static class SshStrictKeyExchange
{
	/// <summary>Tells whether strict key exchange is agreed.</summary>
	/// <param name="client">The client's first message.</param>
	/// <param name="server">The server's first message.</param>
	/// <returns><see langword="true"/> when both sides offered a matching pair of markers.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static bool IsAgreed(SshKeyExchangeInit client, SshKeyExchangeInit server) => throw new NotImplementedException();
}
