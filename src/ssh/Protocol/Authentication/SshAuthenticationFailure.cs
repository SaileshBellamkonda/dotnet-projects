// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>SSH_MSG_USERAUTH_FAILURE.</summary>
/// <remarks>Specification: RFC 4252 section 5.1.</remarks>
public sealed record SshAuthenticationFailure
{
	/// <summary>Gets the methods that can continue.</summary>
	/// <value>The names in the server's order; empty when none can.</value>
	public required IReadOnlyList<string> Methods { get; init; }

	/// <summary>Gets a value indicating whether the request succeeded and more authentication is needed.</summary>
	/// <value>The <c>partial success</c> field.</value>
	public required bool PartialSuccess { get; init; }
}
