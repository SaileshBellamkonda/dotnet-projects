// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>The fields of a <c>password</c> request.</summary>
/// <remarks>
/// <para>
/// Whoever holds an instance clears the characters when the request is done.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public sealed record SshPasswordFields
{
	/// <summary>Gets the password; in a change request, the old one.</summary>
	/// <value>The characters, before any preparation.</value>
	public required ReadOnlyMemory<char> Password { get; init; }

	/// <summary>Gets the new password of a change request.</summary>
	/// <value><see langword="null"/> for a request that changes nothing.</value>
	public ReadOnlyMemory<char>? NewPassword { get; init; }
}
