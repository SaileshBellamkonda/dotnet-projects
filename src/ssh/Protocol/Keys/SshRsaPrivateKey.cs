// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>An RSA private key, as a host key or a user key.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 8332 section 3.</remarks>
public sealed class SshRsaPrivateKey : ISshPrivateKey
{
	private readonly RSA _key;

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	/// <summary>Initializes a new instance of the <see cref="SshRsaPrivateKey"/> class.</summary>
	/// <param name="key">The key, which this instance disposes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public SshRsaPrivateKey(RSA key)
	{
		ArgumentNullException.ThrowIfNull(key);
		PublicKey = SshKeyEncoding.Rsa(key.ExportParameters(includePrivateParameters: false));
		_key = key;
	}

	/// <inheritdoc />
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; } = ["rsa-sha2-512", "rsa-sha2-256"];

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		HashAlgorithmName hash = algorithm switch
		{
			"rsa-sha2-256" => HashAlgorithmName.SHA256,
			"rsa-sha2-512" => HashAlgorithmName.SHA512,
			_ => throw new SshKeyException($"An RSA key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported },
		};
		cancellationToken.ThrowIfCancellationRequested();
		byte[] value;

		try
		{
			lock (_gate)
			{
				value = _key.SignData(data.Span, hash, RSASignaturePadding.Pkcs1);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		return ValueTask.FromResult(SshKeyEncoding.Signature(algorithm, value));
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the key does not allow its export.</exception>
	public Memory<byte> ExportPkcs8PrivateKey()
	{
		try
		{
			lock (_gate)
			{
				return _key.ExportPkcs8PrivateKey();
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key cannot be exported.", exception) { Failure = SshKeyFailure.Unsupported };
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the key does not allow its export.</exception>
	public Memory<byte> ExportAgentPrivateKey()
	{
		RSAParameters parameters;

		try
		{
			lock (_gate)
			{
				parameters = _key.ExportParameters(includePrivateParameters: true);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key cannot be exported.", exception) { Failure = SshKeyFailure.Unsupported };
		}

		try
		{
			return SshAgentKeyForm.WriteRsa(parameters);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(parameters.D);
			CryptographicOperations.ZeroMemory(parameters.P);
			CryptographicOperations.ZeroMemory(parameters.Q);
			CryptographicOperations.ZeroMemory(parameters.DP);
			CryptographicOperations.ZeroMemory(parameters.DQ);
			CryptographicOperations.ZeroMemory(parameters.InverseQ);
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		lock (_gate)
		{
			_key.Dispose();
		}
	}
}
