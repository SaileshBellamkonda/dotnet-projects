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
/// What the peer announced is read from <see cref="ISshConnection.PeerExtensions"/>. A registered instance is shared
/// between connections. The libraries ignore names they do not know.
/// </para>
/// <para>
/// Specification: RFC 8308 sections 2.3 and 2.5.
/// </para>
/// </remarks>
public interface ISshExtension
{
	/// <summary>Gets the extension name.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Gets the value to announce on a connection.</summary>
	/// <param name="connection">
	/// The connection the message goes out on. A server can be asked again just before it reports authentication
	/// success, when <see cref="ISshConnection.UserName"/> is known.
	/// </param>
	/// <returns>
	/// The encoded value, which is handed over and not changed afterwards, or <see langword="null"/> to leave the
	/// extension out. An empty value is a value.
	/// </returns>
	ReadOnlyMemory<byte>? GetValue(ISshConnection connection);
}
