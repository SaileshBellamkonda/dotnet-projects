// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// How a key exchange method encodes its shared secret in the exchange hash and in key derivation.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7.2; RFC 8731 section 3.1; RFC 10042 section 2.5.
/// </para>
/// </remarks>
public enum SshSharedSecretEncoding
{
	/// <summary>The bytes are read as an unsigned big-endian integer and encoded as an mpint.</summary>
	Mpint,

	/// <summary>The bytes are encoded unchanged as a string.</summary>
	ByteString,
}
