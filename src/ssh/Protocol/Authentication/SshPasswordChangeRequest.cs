// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>SSH_MSG_USERAUTH_PASSWD_CHANGEREQ.</summary>
/// <remarks>Specification: RFC 4252 section 8.</remarks>
public sealed record SshPasswordChangeRequest
{
	/// <summary>Gets the text to show the user, as the peer sent it.</summary>
	/// <value>Untrusted text; control characters are still in it.</value>
	public required string Prompt { get; init; }

	/// <summary>Gets the language of the text.</summary>
	/// <value>A language tag, often empty.</value>
	public required string LanguageTag { get; init; }
}
