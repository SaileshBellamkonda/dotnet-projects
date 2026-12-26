// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>What a server knows of one key exchange when it hands it to the authority.</summary>
/// <remarks>
/// <para>
/// The server's own KEXINIT and the session identifier are not part of it: the authority has its own.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.1 and 8.
/// </para>
/// </remarks>
public sealed class SshServerKeyExchangeRequest
{
	/// <summary>Gets the client's identification line, without CR LF.</summary>
	/// <value>As the client sent it.</value>
	public required ReadOnlyMemory<byte> ClientIdentification { get; init; }

	/// <summary>Gets the server's identification line, without CR LF.</summary>
	/// <value>As the server sent it.</value>
	public required ReadOnlyMemory<byte> ServerIdentification { get; init; }

	/// <summary>Gets the payload of the client's KEXINIT.</summary>
	/// <value>As the client sent it.</value>
	public required ReadOnlyMemory<byte> ClientInit { get; init; }
}
