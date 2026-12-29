// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// Makes the SSHFP records to publish for a host key.
/// </summary>
/// <remarks>
/// <para>
/// Only key types with an assigned algorithm number have records.
/// </para>
/// <para>
/// Specification: RFC 4255 section 3.1; RFC 6594 sections 4 and 5; RFC 7479 section 3.
/// </para>
/// </remarks>
public static class SshSshfpRecordWriter
{
	/// <summary>Makes the records of a key.</summary>
	/// <param name="hostKey">The host key.</param>
	/// <param name="records">The records, with SHA-256 fingerprints; empty when the key type has no number.</param>
	/// <returns><see langword="false"/> when the key type has no assigned algorithm number.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="hostKey"/> is <see langword="null"/>.</exception>
	public static bool TryCreateRecords(SshPublicKey hostKey, out IReadOnlyList<SshSshfpRecord> records)
	{
		ArgumentNullException.ThrowIfNull(hostKey);
		records = SshSshfpNumbers.TryGetAlgorithm(hostKey.KeyType, out byte algorithm)
			? [new SshSshfpRecord(algorithm, SshSshfpNumbers.SHA256_TYPE, SHA256.HashData(hostKey.Blob.Span))]
			: [];

		return records.Count > 0;
	}
}
