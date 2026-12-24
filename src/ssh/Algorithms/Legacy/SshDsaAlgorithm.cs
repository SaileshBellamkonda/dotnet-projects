// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>The signature algorithm <c>ssh-dss</c>: DSA with SHA-1.</summary>
/// <remarks>Specification: RFC 4253 section 6.6.</remarks>
internal sealed class SshDsaAlgorithm : ISshPublicKeyAlgorithm
{
	public string Name => SshLegacyAlgorithmNames.SSH_DSS;

	public string KeyType => SshLegacyAlgorithmNames.SSH_DSS;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-dss is DSA (RFC 4253 section 6.6); only a consumer that adds the legacy algorithms gets it.")]
	[SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "ssh-dss is DSA (RFC 4253 section 6.6); only a consumer that adds the legacy algorithms gets it.")]
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		if (!SshDsaEncoding.TryRead(publicKey.Blob.Span, out DSAParameters parameters))
		{
			return false;
		}

		try
		{
			SshDataReader reader = new(signature);

			if (reader.ReadName() != Name)
			{
				return false;
			}

			ReadOnlySpan<byte> pair = reader.ReadString();

			if (reader.Remaining != 0 || pair.Length != 2 * SshDsaEncoding.SUBGROUP_LENGTH)
			{
				return false;
			}

			using DSA dsa = DSA.Create(parameters);

			return dsa.VerifyData(data, pair, HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshDsaAlgorithm;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshDsaAlgorithm).GetHashCode(StringComparison.Ordinal);
}
