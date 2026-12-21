// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What a host key verifier says about a key. Only <see cref="Trusted"/> lets the connection continue.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4.
/// </para>
/// </remarks>
public enum SshHostKeyDecision
{
	/// <summary>
	/// Nothing is known about the key. Another source of trust can be asked, and when none trusts it the key is
	/// refused.
	/// </summary>
	Unknown,

	/// <summary>The key belongs to the server.</summary>
	Trusted,

	/// <summary>Another key is known for this host and port. This is reported apart from an unknown key.</summary>
	Changed,

	/// <summary>The key is revoked. This wins over any entry that trusts it.</summary>
	Revoked,

	/// <summary>The key is refused and no other source of trust is asked.</summary>
	Rejected,
}
