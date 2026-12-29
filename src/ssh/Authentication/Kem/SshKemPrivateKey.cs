// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// An ML-KEM decapsulation key in memory.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 section 5.
/// </para>
/// </remarks>
public sealed class SshKemPrivateKey : ISshKemPrivateKey
{
	private readonly MLKem _key;
	private readonly SshKemParameterSet _set;

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	/// <summary>Creates the key.</summary>
	/// <param name="key">The ML-KEM key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the key is not of ML-KEM-512, ML-KEM-768 or ML-KEM-1024.</exception>
	public SshKemPrivateKey(MLKem key)
	{
		ArgumentNullException.ThrowIfNull(key);
		_set = SshKemParameterSet.All.FirstOrDefault(set => set.Set == key.Algorithm)
			?? throw new ArgumentException("The key is of no ML-KEM parameter set that the method names.", nameof(key));

		ArrayBufferWriter<byte> blob = new();
		SshDataWriter writer = new(blob);
		writer.WriteString(_set.KeyFormat);
		writer.WriteString(key.ExportEncapsulationKey());
		PublicKey = new SshPublicKey { KeyType = _set.KeyFormat, Blob = blob.WrittenSpan.ToArray() };
		_key = key;
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	public string Algorithm => _set.Algorithm;

	/// <inheritdoc/>
	public ValueTask DecapsulateAsync(ReadOnlyMemory<byte> ciphertext, Memory<byte> sharedSecret, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			_key.Decapsulate(ciphertext.Span, sharedSecret.Span);
		}

		return ValueTask.CompletedTask;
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
