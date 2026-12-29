// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>One of the three ML-DSA key types.</summary>
/// <remarks>Specification: draft-sfluhrer-ssh-mldsa-08 section 3; RFC 9881 section 2 for the object identifiers.</remarks>
internal sealed class SshMlDsaParameterSet
{
	private SshMlDsaParameterSet(string name, MLDsaAlgorithm algorithm, string objectIdentifier)
	{
		Name = name;
		Algorithm = algorithm;
		ObjectIdentifier = objectIdentifier;
	}

	public static IReadOnlyList<SshMlDsaParameterSet> All { get; } =
	[
		new(SshExperimentalAlgorithmNames.SSH_MLDSA_44, MLDsaAlgorithm.MLDsa44, "2.16.840.1.101.3.4.3.17"),
		new(SshExperimentalAlgorithmNames.SSH_MLDSA_65, MLDsaAlgorithm.MLDsa65, "2.16.840.1.101.3.4.3.18"),
		new(SshExperimentalAlgorithmNames.SSH_MLDSA_87, MLDsaAlgorithm.MLDsa87, "2.16.840.1.101.3.4.3.19"),
	];

	public string Name { get; }

	public MLDsaAlgorithm Algorithm { get; }

	public string ObjectIdentifier { get; }

	public static SshMlDsaParameterSet? Find(MLDsaAlgorithm algorithm) => All.FirstOrDefault(set => set.Algorithm == algorithm);
}
