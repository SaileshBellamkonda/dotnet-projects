// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// An extension that lets the server's order of algorithms decide a key exchange.
/// </summary>
/// <remarks>
/// <para>
/// It is registered as any other extension, and a connection takes one of them. It chooses no algorithm: the library
/// picks only what both sides list and it knows, in the order of the client or, where this says so, of the server.
/// Strict key exchange, the security profile and the guessed packet rules are the same either way. An exception ends the
/// handshake.
/// </para>
/// <para>
/// Specification: draft-bider-ssh-server-algs-00 sections 3 and 4.
/// </para>
/// </remarks>
[Experimental("GBSSH010", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-extensions.html")]
public interface ISshAlgorithmPreference : ISshExtension
{
	/// <summary>Gets the name this side adds to its key exchange names, which is never chosen as a method.</summary>
	/// <param name="isServer">Whether this side is the server.</param>
	/// <returns>
	/// The name, or <see langword="null"/> for none: printable US-ASCII without a comma, and no name that means something
	/// else, or the handshake ends.
	/// </returns>
	string? GetIndicator(bool isServer);

	/// <summary>Says whether the server's order decides one round of key exchange.</summary>
	/// <param name="clientNames">The key exchange names of the client, as it sent them.</param>
	/// <param name="serverNames">The key exchange names of the server, as it sent them.</param>
	/// <returns><see langword="true"/> for the server's order; <see langword="false"/> for the client's.</returns>
	bool ServerOrderApplies(IReadOnlyList<string> clientNames, IReadOnlyList<string> serverNames);
}
