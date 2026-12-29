// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// One algorithm of the method: its name, the name of its keys and its ML-KEM parameter set.
/// </summary>
/// <remarks>
/// <para>Specification: draft-liu-sshm-kem-userauth-00 section 5.1.</para>
/// </remarks>
public sealed class SshKemParameterSet
{
	private SshKemParameterSet(string algorithm, string keyFormat, MLKemAlgorithm set)
	{
		Algorithm = algorithm;
		KeyFormat = keyFormat;
		Set = set;
	}

	/// <summary>Gets every algorithm, ML-KEM-768 first.</summary>
	public static IReadOnlyList<SshKemParameterSet> All { get; } =
	[
		new(SshKemAlgorithmNames.SSH_MLKEM_768_HMAC_SHA256, SshKemAlgorithmNames.SSH_MLKEM_768, MLKemAlgorithm.MLKem768),
		new(SshKemAlgorithmNames.SSH_MLKEM_1024_HMAC_SHA256, SshKemAlgorithmNames.SSH_MLKEM_1024, MLKemAlgorithm.MLKem1024),
		new(SshKemAlgorithmNames.SSH_MLKEM_512_HMAC_SHA256, SshKemAlgorithmNames.SSH_MLKEM_512, MLKemAlgorithm.MLKem512),
	];

	/// <summary>Gets the algorithm name.</summary>
	public string Algorithm { get; }

	/// <summary>Gets the first string of a public key blob of this algorithm.</summary>
	public string KeyFormat { get; }

	/// <summary>Gets the ML-KEM parameter set.</summary>
	public MLKemAlgorithm Set { get; }

	/// <summary>Finds an algorithm by its name.</summary>
	/// <param name="algorithm">The algorithm name.</param>
	/// <returns>The algorithm, or <see langword="null"/> when there is none of that name.</returns>
	public static SshKemParameterSet? Find(string algorithm) => All.FirstOrDefault(set => set.Algorithm == algorithm);
}
