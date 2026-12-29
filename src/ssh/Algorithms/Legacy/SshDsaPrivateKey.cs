// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>A DSA private key.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 9987 section 5.2.</remarks>
internal sealed class SshDsaPrivateKey(DSA key, SshPublicKey publicKey) : ISshPrivateKey
{
	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	public SshPublicKey PublicKey => publicKey;

	public IReadOnlyList<string> Algorithms { get; } = [SshLegacyAlgorithmNames.SSH_DSS];

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-dss is what a consumer adds.")]
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != SshLegacyAlgorithmNames.SSH_DSS)
		{
			throw new SshKeyException($"A DSA key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] pair;

		try
		{
			lock (_gate)
			{
				pair = key.SignData(data.ToArray(), HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(SshLegacyAlgorithmNames.SSH_DSS);
		writer.WriteString(pair);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(buffer.WrittenMemory);
	}

	public Memory<byte> ExportPkcs8PrivateKey()
	{
		try
		{
			lock (_gate)
			{
				return key.ExportPkcs8PrivateKey();
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key cannot be exported.", exception) { Failure = SshKeyFailure.Unsupported };
		}
	}

	public Memory<byte> ExportAgentPrivateKey()
	{
		DSAParameters parameters;

		try
		{
			lock (_gate)
			{
				parameters = key.ExportParameters(includePrivateParameters: true);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key cannot be exported.", exception) { Failure = SshKeyFailure.Unsupported };
		}

		// Room for everything at once, so that no buffer with a part of the key is left behind by growth.
		ArrayBufferWriter<byte> buffer = new(5 * (SshDsaEncoding.MAXIMUM_PRIME_LENGTH + 8));

		try
		{
			SshDataWriter writer = new(buffer);
			SshDsaEncoding.WritePositive(ref writer, parameters.P);
			SshDsaEncoding.WritePositive(ref writer, parameters.Q);
			SshDsaEncoding.WritePositive(ref writer, parameters.G);
			SshDsaEncoding.WritePositive(ref writer, parameters.Y);
			SshDsaEncoding.WritePositive(ref writer, parameters.X);

			return buffer.WrittenSpan.ToArray();
		}
		finally
		{
			buffer.Clear();
			CryptographicOperations.ZeroMemory(parameters.X);
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			key.Dispose();
		}
	}
}
