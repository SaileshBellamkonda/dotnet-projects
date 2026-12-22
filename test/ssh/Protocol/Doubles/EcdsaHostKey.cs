// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// An <c>ecdsa-sha2-nistp256</c> host key made with <see cref="ECDsa"/> of the .NET class library, with the blob and
/// signature layouts of RFC 5656 section 3.1.
/// </summary>
internal sealed class EcdsaHostKey : ISshSigner, IDisposable
{
	public const string ALGORITHM = "ecdsa-sha2-nistp256";

	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

	public EcdsaHostKey()
	{
		ECPoint point = _key.ExportParameters(includePrivateParameters: false).Q;
		byte[] encoded = [4, .. point.X!, .. point.Y!];
		PublicKey = new SshPublicKey
		{
			KeyType = ALGORITHM,
			Blob = new PeerDataWriter().WriteString(ALGORITHM).WriteString("nistp256").WriteString(encoded).ToArray(),
		};
	}

	public SshPublicKey PublicKey { get; }

	public IReadOnlyList<string> Algorithms { get; } = [ALGORITHM];

	/// <summary>Signs data as the signature field of an exchange reply.</summary>
	public byte[] Sign(ReadOnlySpan<byte> data)
	{
		byte[] signature = _key.SignData(data.ToArray(), HashAlgorithmName.SHA256);
		int half = signature.Length / 2;
		byte[] values = new PeerDataWriter()
			.WriteMpint(new BigInteger(signature.AsSpan(0, half), isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(signature.AsSpan(half), isUnsigned: true, isBigEndian: true))
			.ToArray();

		return new PeerDataWriter().WriteString(ALGORITHM).WriteString(values).ToArray();
	}

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ReadOnlyMemory<byte>>(Sign(data.Span));

	public void Dispose() => _key.Dispose();
}
