// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// One question of an agent to its user about the use of a key.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 9.2; RFC 9987 section 5.6.
/// </para>
/// </remarks>
public sealed class SshAgentConfirmationRequest
{
	/// <summary>Gets the text to show.</summary>
	/// <value>
	/// It names the key and its comment. The comment came from a client, so its control characters, line breaks included,
	/// are escaped.
	/// </value>
	public required string Prompt { get; init; }

	/// <summary>Gets the key that would sign.</summary>
	/// <value>The public key.</value>
	public required SshPublicKey PublicKey { get; init; }
}
