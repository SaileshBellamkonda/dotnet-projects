// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>An ECDSA private key on a NIST curve, as a host key or a user key.</summary>
/// <remarks>Specification: RFC 5656 section 3.1.</remarks>
public sealed class SshEcdsaPrivateKey : ISshPrivateKey
{
	private readonly ECDsa _key;
	private readonly SshNistCurve _curve;

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	/// <summary>Initializes a new instance of the <see cref="SshEcdsaPrivateKey"/> class.</summary>
	/// <param name="key">The key, which this instance disposes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the curve is not nistP256, nistP384 or nistP521.</exception>
	public SshEcdsaPrivateKey(ECDsa key)
	{
		ArgumentNullException.ThrowIfNull(key);
		ECParameters parameters = key.ExportParameters(includePrivateParameters: false);
		_curve = SshNistCurve.Find(parameters.Curve)
			?? throw new ArgumentException("The curve is not nistP256, nistP384 or nistP521.", nameof(key));
		PublicKey = SshKeyEncoding.Ecdsa(_curve, parameters.Q);
		Algorithms = [_curve.AlgorithmName];
		_key = key;
	}

	/// <inheritdoc />
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; }

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != _curve.AlgorithmName)
		{
			throw new SshKeyException($"This key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] value;

		try
		{
			lock (_gate)
			{
				value = _key.SignData(data.Span, _curve.Hash);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		// .NET gives r and s at a fixed width; the blob holds each as an mpint.
		ArrayBufferWriter<byte> values = new();
		SshDataWriter writer = new(values);
		writer.WriteMpint(new BigInteger(value.AsSpan(0, value.Length / 2), isUnsigned: true, isBigEndian: true));
		writer.WriteMpint(new BigInteger(value.AsSpan(value.Length / 2), isUnsigned: true, isBigEndian: true));

		return ValueTask.FromResult(SshKeyEncoding.Signature(algorithm, values.WrittenSpan));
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
		ECParameters parameters;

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
			return SshAgentKeyForm.WriteEcdsa(_curve, parameters);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(parameters.D);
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
