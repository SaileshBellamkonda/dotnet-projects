// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// The data of one SSHFP record.
/// </summary>
/// <param name="Algorithm">The key's algorithm number: 1 RSA, 2 DSS, 3 ECDSA, 4 Ed25519.</param>
/// <param name="FingerprintType">The digest's number: 1 SHA-1, 2 SHA-256.</param>
/// <param name="Fingerprint">The digest of the public key blob.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4255 section 3.1; RFC 6594 sections 3 and 4; RFC 7479 section 2.
/// </para>
/// </remarks>
public readonly record struct SshSshfpRecord(byte Algorithm, byte FingerprintType, ReadOnlyMemory<byte> Fingerprint);
