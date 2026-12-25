// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// How the packet length field of a cipher travels.
/// </summary>
/// <remarks>
/// <para>
/// A cipher that is an authenticated encryption mode declares how its length travels; AES-GCM sends it in clear and
/// authenticates it as associated data.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.3; RFC 5647 sections 7.2 and 7.3; draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7.
/// </para>
/// </remarks>
public enum SshPacketLengthEncoding
{
	/// <summary>In clear.</summary>
	Clear,

	/// <summary>Encrypted as part of the first cipher block of the packet.</summary>
	EncryptedWithPacket,

	/// <summary>Encrypted on its own, so that it can be read from its four bytes alone.</summary>
	EncryptedSeparately,
}
