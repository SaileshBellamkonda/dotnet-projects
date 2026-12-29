// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The kinds of algorithm two peers negotiate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public enum SshAlgorithmCategory
{
	/// <summary>Key exchange method.</summary>
	KeyExchange,

	/// <summary>Server host key algorithm.</summary>
	HostKey,

	/// <summary>Encryption algorithm, in either direction.</summary>
	Cipher,

	/// <summary>MAC algorithm, in either direction.</summary>
	Mac,

	/// <summary>Compression method, in either direction.</summary>
	Compression,
}
