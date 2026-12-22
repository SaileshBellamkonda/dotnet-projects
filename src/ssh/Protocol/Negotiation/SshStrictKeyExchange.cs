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
	private const string CLIENT_MARKER = "kex-strict-c";
	private const string SERVER_MARKER = "kex-strict-s";
	private const string EARLIER_CLIENT_MARKER = "kex-strict-c-v00@openssh.com";
	private const string EARLIER_SERVER_MARKER = "kex-strict-s-v00@openssh.com";

	/// <summary>Tells whether strict key exchange is agreed.</summary>
	/// <param name="client">The client's first message.</param>
	/// <param name="server">The server's first message.</param>
	/// <returns><see langword="true"/> when both sides offered a matching pair of markers.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static bool IsAgreed(SshKeyExchangeInit client, SshKeyExchangeInit server)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(server);

		return Offered(CLIENT_MARKER, SERVER_MARKER) || Offered(EARLIER_CLIENT_MARKER, EARLIER_SERVER_MARKER);

		bool Offered(string ofClient, string ofServer) =>
			client.KeyExchangeAlgorithms.Contains(ofClient, StringComparer.Ordinal)
			&& server.KeyExchangeAlgorithms.Contains(ofServer, StringComparer.Ordinal);
	}

	/// <summary>Gets the markers a side adds to its first key exchange list, after its methods.</summary>
	internal static IReadOnlyList<string> Markers(bool server) =>
		server ? [SERVER_MARKER, EARLIER_SERVER_MARKER] : [CLIENT_MARKER, EARLIER_CLIENT_MARKER];

	/// <summary>Tells whether a name is a marker, which is never a method.</summary>
	internal static bool IsMarker(string name) => name is CLIENT_MARKER or SERVER_MARKER or EARLIER_CLIENT_MARKER or EARLIER_SERVER_MARKER;
}
