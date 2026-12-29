// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// How the host key of one connection is judged, in place of what is registered with the client.
/// </summary>
/// <remarks>
/// <para>
/// A trust is told apart from another by reference: connections are shared only between callers that use the same
/// instance.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public sealed class SshHostTrust
{
	/// <summary>Gets what decides whether the host key is trusted.</summary>
	/// <value>The verifier.</value>
	public required ISshHostKeyVerifier Verifier { get; init; }

	/// <summary>Gets what is asked about an unknown key.</summary>
	/// <value><see langword="null"/>, the default, to refuse unknown keys.</value>
	public ISshUnknownHostKeyPolicy? UnknownKeys { get; init; }
}
