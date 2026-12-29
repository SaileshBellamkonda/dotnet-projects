// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>A signer that presents any blob, well formed or not, under any certificate name.</summary>
internal sealed class CertificateCredential(string keyType, byte[] blob, SubjectKey key, params string[] algorithms) : ISshSigner
{
	private const string VENDOR = "-cert-v01@openssh.com";

	private readonly SubjectKey _key = key;

	public SshPublicKey PublicKey { get; } = new() { KeyType = keyType, Blob = blob };

	public IReadOnlyList<string> Algorithms { get; } = algorithms.Length > 0 ? algorithms : Names(keyType);

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		string plain = algorithm.Replace(VENDOR, string.Empty, StringComparison.Ordinal).Replace("-cert", string.Empty, StringComparison.Ordinal);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(_key.Sign(plain, data.Span));
	}

	// An RSA certificate is asked for under the SHA-2 names of its own form.
	private static string[] Names(string keyType)
	{
		if (!keyType.StartsWith("ssh-rsa-", StringComparison.Ordinal))
		{
			return [keyType];
		}

		string suffix = keyType["ssh-rsa".Length..];

		return ["rsa-sha2-512" + suffix, "rsa-sha2-256" + suffix];
	}
}
