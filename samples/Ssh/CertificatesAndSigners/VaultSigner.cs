// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.CertificatesAndSigners;

/// <summary>
/// A signer of an application's own. It stands for a key that stays in a vault: the libraries ask for signatures and
/// never see the private key.
/// </summary>
/// <remarks>
/// <para>
/// Here the vault is an <see cref="ECDsa"/> of this process. A real one would be called over its own protocol.
/// </para>
/// <para>
/// Specification: RFC 5656 sections 3.1 and 3.1.2.
/// </para>
/// </remarks>
internal sealed class VaultSigner : ISshSigner, IDisposable
{
	private const string ALGORITHM = "ecdsa-sha2-nistp256";

	private readonly ECDsa _vault = ECDsa.Create(ECCurve.NamedCurves.nistP256);
	private readonly string _name;

	/// <summary>Initializes a new instance of the <see cref="VaultSigner"/> class with a new key.</summary>
	/// <param name="name">What the sample calls the key when it signs.</param>
	public VaultSigner(string name)
	{
		_name = name;
		ECParameters parameters = _vault.ExportParameters(includePrivateParameters: false);
		// An exported public key always holds both coordinates of its point.
		byte[] point = [4, .. parameters.Q.X!, .. parameters.Q.Y!];
		PublicKey = new SshPublicKey
		{
			KeyType = ALGORITHM,
			Blob = new WireWriter().Text(ALGORITHM).Text("nistp256").Bytes(point).ToArray(),
		};
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms { get; } = [ALGORITHM];

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != ALGORITHM)
		{
			throw new SshKeyException($"The key '{_name}' signs {ALGORITHM} only.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		Console.WriteLine($"  vault: signed {data.Length} bytes with '{_name}'");

		// .NET returns r and s side by side; SSH sends each as a number of its own.
		byte[] signature = _vault.SignData(data.Span, HashAlgorithmName.SHA256);
		byte[] numbers = new WireWriter().Number(signature.AsSpan(0, 32)).Number(signature.AsSpan(32)).ToArray();

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new WireWriter().Text(ALGORITHM).Bytes(numbers).ToArray());
	}

	/// <inheritdoc/>
	public void Dispose() => _vault.Dispose();
}
