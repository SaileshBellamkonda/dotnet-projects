// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>The fields of a <c>keyboard-interactive</c> request.</summary>
/// <remarks>Specification: RFC 4256 section 3.1.</remarks>
public sealed record SshKeyboardInteractiveFields
{
	/// <summary>Gets the language tag, which is deprecated.</summary>
	/// <value>Empty from a current client.</value>
	public required string LanguageTag { get; init; }

	/// <summary>Gets the submethods the client prefers.</summary>
	/// <value>Empty unless the user configured a preference.</value>
	public required string Submethods { get; init; }
}
