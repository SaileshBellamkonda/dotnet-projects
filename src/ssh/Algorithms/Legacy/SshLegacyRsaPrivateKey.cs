// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>An RSA private key that signs with <c>ssh-rsa</c> besides the names of the key it wraps.</summary>
/// <remarks>Specification: RFC 4253 section 6.6.</remarks>
internal sealed class SshLegacyRsaPrivateKey : ISshPrivateKey
{
	private const string SHA1_NAME = SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE;

	private readonly ISshPrivateKey _key;
	private readonly RSA _sha1 = RSA.Create();

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	public SshLegacyRsaPrivateKey(ISshPrivateKey key)
	{
		_key = key;
		// A key under 2048 bits is one for ssh-rsa only: the SHA-2 names keep their minimum.
		Algorithms = new SshRsaKeyType().IsValidPublicKey(key.PublicKey.Blob.Span) ? [.. key.Algorithms, SHA1_NAME] : [SHA1_NAME];
		Memory<byte> exported = key.ExportPkcs8PrivateKey();

		try
		{
			_sha1.ImportPkcs8PrivateKey(exported.Span, out _);
		}
		catch (CryptographicException)
		{
			_sha1.Dispose();

			throw;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(exported.Span);
		}
	}

	public SshPublicKey PublicKey => _key.PublicKey;

	public IReadOnlyList<string> Algorithms { get; }

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-rsa is what a consumer adds.")]
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != SHA1_NAME)
		{
			return Algorithms.Contains(algorithm)
				? _key.SignAsync(algorithm, data, cancellationToken)
				: throw new SshKeyException($"This RSA key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] value;

		try
		{
			lock (_gate)
			{
				value = _sha1.SignData(data.Span, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(SHA1_NAME);
		writer.WriteString(value);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(buffer.WrittenMemory);
	}

	public Memory<byte> ExportPkcs8PrivateKey() => _key.ExportPkcs8PrivateKey();

	public Memory<byte> ExportAgentPrivateKey() => _key.ExportAgentPrivateKey();

	public void Dispose()
	{
		lock (_gate)
		{
			_sha1.Dispose();
		}

		_key.Dispose();
	}
}
