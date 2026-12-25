// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// An extension that this side announces during extension negotiation.
/// </summary>
/// <remarks>
/// <para>
/// A side sends its extension information once, right after its first NEWKEYS, before user authentication and before
/// there is a connection object; the optional second message of a server is not sent. What the peer announced is read
/// from <see cref="ISshConnection.PeerExtensions"/>. A registered instance is shared between connections. The libraries
/// ignore names they do not know.
/// </para>
/// <para>
/// Specification: RFC 8308 sections 2.3, 2.4 and 2.5.
/// </para>
/// </remarks>
public interface ISshExtension
{
	/// <summary>Gets the extension name.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Gets the value to announce after a key exchange.</summary>
	/// <param name="context">The side that sends, the session and what was negotiated.</param>
	/// <returns>
	/// The encoded value, which is handed over and not changed afterwards, or <see langword="null"/> to leave the
	/// extension out. An empty value is a value.
	/// </returns>
	ReadOnlyMemory<byte>? GetValue(SshExtensionContext context);
}
