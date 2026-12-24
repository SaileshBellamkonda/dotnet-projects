// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.MlDsa;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// An ML-DSA private key: <c>ssh-mldsa-44</c>, <c>-65</c> or <c>-87</c>.
/// </summary>
/// <remarks>
/// <para>
/// It signs pure ML-DSA with an empty context. Its PKCS#8 form keeps the 32 byte seed when the key has one. An agent is
/// given the seed, so a key that has none cannot be added to one.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 sections 5 and 6.
/// </para>
/// </remarks>
public sealed class SshMlDsaPrivateKey : ISshPrivateKey
{
	private readonly MLDsa _key;

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	/// <summary>Creates the key.</summary>
	/// <param name="key">The key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the key is not of ML-DSA-44, ML-DSA-65 or ML-DSA-87.</exception>
	public SshMlDsaPrivateKey(MLDsa key)
	{
		ArgumentNullException.ThrowIfNull(key);
		SshMlDsaParameterSet set = SshMlDsaParameterSet.Find(key.Algorithm)
			?? throw new ArgumentException("The key is of no ML-DSA parameter set that SSH names.", nameof(key));
		PublicKey = SshPostQuantumEncoding.PublicKey(set.Name, key.ExportMLDsaPublicKey());
		Algorithms = [set.Name];
		_key = key;
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms { get; }

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != PublicKey.KeyType)
		{
			throw SshPostQuantumEncoding.OtherAlgorithm(algorithm);
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] value;

		try
		{
			lock (_gate)
			{
				value = new byte[_key.Algorithm.SignatureSizeInBytes];
				_key.SignData(data.Span, value, []);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(SshPostQuantumEncoding.Blob(PublicKey.KeyType, value));
	}

	/// <inheritdoc/>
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
			throw SshPostQuantumEncoding.NoExport(exception);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">Thrown when the key has no seed or does not allow its export.</exception>
	public Memory<byte> ExportAgentPrivateKey()
	{
		byte[] seed = [];

		try
		{
			byte[] publicValue;

			lock (_gate)
			{
				seed = new byte[_key.Algorithm.PrivateSeedSizeInBytes];
				_key.ExportMLDsaPrivateSeed(seed);
				publicValue = _key.ExportMLDsaPublicKey();
			}

			return SshPostQuantumEncoding.AgentForm(publicValue, seed);
		}
		catch (CryptographicException exception)
		{
			throw SshPostQuantumEncoding.NoExport(exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(seed);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			_key.Dispose();
		}
	}
}
