// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// How a key exchange method proves the server to the client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 7 and 10; RFC 4462 section 2.1.
/// </para>
/// </remarks>
public enum SshServerProof
{
	/// <summary>
	/// The server signs the exchange hash with its host key. The libraries verify the signature after the method
	/// returns, and fail the exchange when it is missing or wrong.
	/// </summary>
	HostSignature,

	/// <summary>The method verifies the server itself before it returns, for example with a GSS-API message code.</summary>
	Method,

	/// <summary>
	/// The server is proved only by its use of the new keys, so the client sends nothing after its service request
	/// until the server has answered it.
	/// </summary>
	Implicit,
}
