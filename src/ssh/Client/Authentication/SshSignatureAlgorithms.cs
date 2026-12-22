// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>Which signature algorithm a client signs with.</summary>
/// <remarks>Specification: RFC 8332 section 3; RFC 8308 section 3.1.</remarks>
internal static class SshSignatureAlgorithms
{
	/// <summary>
	/// Picks the algorithm to sign with: the first of the signer's that the server lists, else the signer's first, and
	/// the SHA-512 name of RSA before the SHA-256 one.
	/// </summary>
	public static string? Choose(IReadOnlyList<string> offered, string[]? accepted)
	{
		string[] usable = [.. offered.Where(static name => name != SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE)];
		bool hasSha512 = usable.Contains(SshPublicKeyAlgorithmNames.RSA_SHA2_512);
		string[] ordered = [.. usable.OrderBy(name => hasSha512 && name == SshPublicKeyAlgorithmNames.RSA_SHA2_256 ? 1 : 0)];

		return (accepted is null ? null : ordered.FirstOrDefault(accepted.Contains)) ?? ordered.FirstOrDefault();
	}
}
