// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The content of SSH_MSG_EXT_INFO.
/// </summary>
/// <remarks>
/// <para>
/// The names and values come from the peer. Unknown names are kept and have no effect; of a repeated name the first value
/// counts.
/// </para>
/// <para>
/// Specification: RFC 8308 sections 2.3, 2.5 and 3.1.
/// </para>
/// </remarks>
public sealed record SshExtensionInfo
{
	/// <summary>Gets the extensions.</summary>
	/// <value>The value of each name, as bytes.</value>
	public required IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Extensions { get; init; }

	/// <summary>Reads the payload of a peer's SSH_MSG_EXT_INFO.</summary>
	/// <param name="payload">The payload, message number included.</param>
	/// <returns>The extensions.</returns>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.ProtocolError"/> when the payload is malformed; a count the payload
	/// cannot hold is refused before anything is sized from it.
	/// </exception>
	public static SshExtensionInfo Parse(ReadOnlySpan<byte> payload) => throw new NotImplementedException();

	/// <summary>Orders the public key algorithms a client tries.</summary>
	/// <param name="configured">The algorithms of the client's keys, in the client's order; legacy ones only where enabled.</param>
	/// <param name="serverSignatureAlgorithms">
	/// The server's <c>server-sig-algs</c>, or <see langword="null"/> when it sent none.
	/// </param>
	/// <returns>
	/// The configured algorithms: those the server lists first, then the others. Nothing is added and nothing is left
	/// out.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="configured"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> OrderSignatureAlgorithms(IReadOnlyList<string> configured, IReadOnlyList<string>? serverSignatureAlgorithms) => throw new NotImplementedException();

	/// <summary>Builds the payload, message number included.</summary>
	/// <returns>The payload.</returns>
	public byte[] ToPayload() => throw new NotImplementedException();

	/// <summary>Reads <c>server-sig-algs</c>.</summary>
	/// <returns>The public key algorithms the server says it accepts, or <see langword="null"/> when it says nothing.</returns>
	public IReadOnlyList<string>? ReadServerSignatureAlgorithms() => throw new NotImplementedException();
}
