// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Signers.CertificateStore.Doubles;

/// <summary>Public key blobs as SSH writes them.</summary>
internal static class TestBlobs
{
	public static SshPublicKey Rsa(RSA key)
	{
		RSAParameters values = key.ExportParameters(includePrivateParameters: false);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(new BigInteger(values.Exponent!, isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(values.Modulus!, isUnsigned: true, isBigEndian: true))
			.ToArray();

		return new SshPublicKey { KeyType = "ssh-rsa", Blob = blob };
	}

	public static SshPublicKey Ecdsa(ECDsa key)
	{
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;
		byte[] blob = new PeerDataWriter()
			.WriteString($"ecdsa-sha2-nistp{key.KeySize}")
			.WriteString($"nistp{key.KeySize}")
			.WriteString([4, .. point.X!, .. point.Y!])
			.ToArray();

		return new SshPublicKey { KeyType = $"ecdsa-sha2-nistp{key.KeySize}", Blob = blob };
	}
}

/// <summary>A consumer's own signer over an RSA key, which keeps what it was asked to sign.</summary>
internal sealed class ConsumerSigner : ISshSigner, IDisposable
{
	private readonly RSA _key = RSA.Create(3072);

	public ConsumerSigner(params IReadOnlyList<string> algorithms)
	{
		Algorithms = algorithms.Count > 0 ? algorithms : ["rsa-sha2-512", "rsa-sha2-256"];
		PublicKey = TestBlobs.Rsa(_key);
	}

	public SshPublicKey PublicKey { get; }

	public IReadOnlyList<string> Algorithms { get; }

	public ConcurrentQueue<(string Algorithm, byte[] Data)> Requests { get; } = new();

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		Requests.Enqueue((algorithm, data.ToArray()));
		HashAlgorithmName hash = algorithm == "rsa-sha2-256" ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512;
		byte[] signature = _key.SignData(data.ToArray(), hash, RSASignaturePadding.Pkcs1);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString(algorithm).WriteString(signature).ToArray());
	}

	public void Dispose() => _key.Dispose();
}

/// <summary>A signer that never finishes on its own.</summary>
internal sealed class WaitingSigner(SshPublicKey publicKey) : ISshSigner
{
	private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public SshPublicKey PublicKey => publicKey;

	public IReadOnlyList<string> Algorithms { get; } = ["rsa-sha2-512"];

	/// <summary>Completes when a signature is asked for.</summary>
	public Task Started => _started.Task;

	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		_started.TrySetResult();
		await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

		return default;
	}
}
