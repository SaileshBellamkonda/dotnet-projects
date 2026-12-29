// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// What one step of a security context produced.
/// </summary>
/// <remarks>Specification: RFC 4462 sections 3.4 and 3.9.</remarks>
public sealed class SshGssStep
{
	/// <summary>Gets the token to send to the peer.</summary>
	/// <value>Empty when there is none; an empty token is never sent.</value>
	public ReadOnlyMemory<byte> OutputToken { get; init; }

	/// <summary>Gets why the step failed.</summary>
	/// <value><see langword="null"/> when it did not fail.</value>
	public SshGssError? Error { get; init; }
}
