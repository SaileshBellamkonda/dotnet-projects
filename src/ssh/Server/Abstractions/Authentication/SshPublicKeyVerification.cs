// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Whether a key may be used.
/// </summary>
/// <remarks>
/// <para>
/// A result that sets nothing refuses the key.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7.
/// </para>
/// </remarks>
public sealed class SshPublicKeyVerification
{
	/// <summary>Gets a value that indicates whether the key may authenticate the user.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Accepted { get; init; }

	/// <summary>Gets the restrictions of the key.</summary>
	/// <value>Empty when it has none.</value>
	public IReadOnlyList<SshAuthorizedKeyOption> Options { get; init; } = [];
}
