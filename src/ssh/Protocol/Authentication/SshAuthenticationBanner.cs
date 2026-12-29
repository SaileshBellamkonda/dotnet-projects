// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>SSH_MSG_USERAUTH_BANNER.</summary>
/// <remarks>Specification: RFC 4252 section 5.4.</remarks>
public sealed record SshAuthenticationBanner
{
	/// <summary>Gets the text, as the peer sent it.</summary>
	/// <value>Untrusted text; control characters are still in it.</value>
	public required string Message { get; init; }

	/// <summary>Gets the language of the text.</summary>
	/// <value>A language tag, often empty.</value>
	public required string LanguageTag { get; init; }
}
