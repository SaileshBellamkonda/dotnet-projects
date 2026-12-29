// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The identification exchange of one connection, as an <see cref="ISshIdentificationExtension"/> takes part in it.
/// </summary>
/// <remarks>
/// <para>
/// A server is asked for its comment, sends its line, and is asked about the client's. A client is asked about the
/// server's line, then for its comment, and sends its line.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.2; draft-gutmann-ssh-preauth-06 section 3.
/// </para>
/// </remarks>
[Experimental("GBSSH010", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-extensions.html")]
public interface ISshIdentificationHandshake
{
	/// <summary>Gets what this side puts first in the comment of its line.</summary>
	/// <param name="peer">The line of the peer; <see langword="null"/> on a server, which writes first.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// The entry, or <see langword="null"/> for none. A comment the host configured follows it after a comma. The line has
	/// to stay printable US-ASCII and at most 255 bytes, or the handshake ends.
	/// </returns>
	ValueTask<string?> GetCommentAsync(SshIdentification? peer, CancellationToken cancellationToken = default);

	/// <summary>Judges the line of the peer.</summary>
	/// <param name="peer">The line of the peer.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns><see langword="false"/> to close the connection without an SSH message.</returns>
	ValueTask<bool> AcceptsAsync(SshIdentification peer, CancellationToken cancellationToken = default);
}
