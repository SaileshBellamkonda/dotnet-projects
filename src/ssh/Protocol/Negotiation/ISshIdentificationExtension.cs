// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// An extension that adds to the comment of the identification line and judges the line of the peer, before any packet.
/// </summary>
/// <remarks>
/// <para>
/// It is registered as any other extension, and a connection takes one of them. Without one the identification exchange
/// is that of RFC 4253. With one, a client reads the line of the server before it sends its own. A peer that is not
/// accepted is sent no SSH message: the connection is closed. An exception, or an answer that does not come within the
/// handshake time, does the same.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.2; draft-gutmann-ssh-preauth-06 section 3.
/// </para>
/// </remarks>
[Experimental("GBSSH010", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-extensions.html")]
public interface ISshIdentificationExtension : ISshExtension
{
	/// <summary>Creates what takes part in the identification exchange of one connection.</summary>
	/// <returns>It.</returns>
	ISshIdentificationHandshake CreateHandshake();
}
