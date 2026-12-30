// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A connection that says how its server identified itself. The connections of the client have this contract.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 4.2.
/// </para>
/// </remarks>
public interface ISshServerIdentificationSource
{
	/// <summary>Gets the identification line the server sent.</summary>
	/// <value>
	/// The line as received, without its line end, such as <c>SSH-2.0-product_1.0 comments</c>. It holds printable
	/// US-ASCII only. The server chose it, so it proves nothing about the server.
	/// </value>
	string ServerIdentification { get; }
}
