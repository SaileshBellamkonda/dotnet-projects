// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>The numbers of an SSHFP record.</summary>
/// <remarks>Specification: RFC 4255 section 3.1; RFC 6594 section 5; RFC 7479 section 2.</remarks>
internal static class SshSshfpNumbers
{
	public const byte SHA1_TYPE = 1;
	public const byte SHA256_TYPE = 2;

	/// <summary>The number of a key type; a certificate and any other type without a number has none.</summary>
	public static bool TryGetAlgorithm(string keyType, out byte algorithm)
	{
		algorithm = keyType switch
		{
			"ssh-rsa" => 1,
			"ssh-dss" => 2,
			"ecdsa-sha2-nistp256" or "ecdsa-sha2-nistp384" or "ecdsa-sha2-nistp521" => 3,
			"ssh-ed25519" => 4,
			_ => 0,
		};

		return algorithm != 0;
	}
}
