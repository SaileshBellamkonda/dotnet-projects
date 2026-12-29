// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// What a host key algorithm can do, and what a key exchange method needs of it.
/// </summary>
/// <remarks>
/// <para>
/// Every host key algorithm and every key exchange method declares at least one capability. A host does not start
/// with one that declares <see cref="None"/>.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
[Flags]
public enum SshHostKeyCapabilities
{
	/// <summary>Nothing is declared.</summary>
	None = 0,

	/// <summary>The key signs.</summary>
	Signature = 1,

	/// <summary>The key encrypts, or takes part in the key agreement.</summary>
	Encryption = 2,
}
