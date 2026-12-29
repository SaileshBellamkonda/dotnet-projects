// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509.Doubles;

/// <summary>The blob of RFC 6187 section 2.1, written by hand so that it can be wrong on purpose.</summary>
internal static class TestBlob
{
	public static byte[] Write(string format, IReadOnlyList<byte[]> certificates, params IReadOnlyList<byte[]> ocspResponses)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteString(format).WriteUInt32((uint)certificates.Count);

		foreach (byte[] certificate in certificates)
		{
			writer.WriteString(certificate);
		}

		writer.WriteUInt32((uint)ocspResponses.Count);

		foreach (byte[] response in ocspResponses)
		{
			writer.WriteString(response);
		}

		return writer.ToArray();
	}

	public static byte[][] Encode(params IReadOnlyList<X509Certificate2> certificates) => [.. certificates.Select(certificate => certificate.RawData)];
}

/// <summary>
/// Presents any blob and signs with any key, so that a peer can send what the library's own signer would refuse to.
/// </summary>
internal sealed class BlobSigner(string algorithm, ReadOnlyMemory<byte> blob, AsymmetricAlgorithm key) : ISshSigner
{
	public SshPublicKey PublicKey { get; } = new() { KeyType = algorithm, Blob = blob };

	public IReadOnlyList<string> Algorithms { get; } = [algorithm];

	/// <summary>A signer over a chain of the leaf's and the intermediates' certificates.</summary>
	public static BlobSigner For(string algorithm, TestIdentity leaf, params IReadOnlyList<X509Certificate2> intermediates) =>
		new(algorithm, TestBlob.Write(algorithm, TestBlob.Encode([leaf.Certificate, .. intermediates])), leaf.Key);

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		PeerDataWriter signature = new();

		if (key is ECDsa ecdsa)
		{
			HashAlgorithmName hash = ecdsa.KeySize switch { 256 => HashAlgorithmName.SHA256, 384 => HashAlgorithmName.SHA384, _ => HashAlgorithmName.SHA512 };
			byte[] pair = ecdsa.SignData(data.Span, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
			byte[] integers = new PeerDataWriter()
				.WriteMpint(new BigInteger(pair.AsSpan(0, pair.Length / 2), isUnsigned: true, isBigEndian: true))
				.WriteMpint(new BigInteger(pair.AsSpan(pair.Length / 2), isUnsigned: true, isBigEndian: true))
				.ToArray();
			string curve = ecdsa.KeySize switch { 256 => "nistp256", 384 => "nistp384", _ => "nistp521" };
			signature.WriteString("ecdsa-sha2-" + curve).WriteString(integers);
		}
		else
		{
			byte[] value = ((RSA)key).SignData(data.Span.ToArray(), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
			signature.WriteString("rsa2048-sha256").WriteString(value);
		}

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(signature.ToArray());
	}
}

/// <summary>ssh-rsa of RFC 4253 section 6.6, which signs with SHA-1.</summary>
internal sealed class RsaSha1Signer(RSA key) : ISshSigner
{
	public SshPublicKey PublicKey { get; } = Blob(key);

	public IReadOnlyList<string> Algorithms { get; } = ["ssh-rsa"];

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
#pragma warning disable CA5350 // ssh-rsa signs with SHA-1 by definition.
		byte[] value = key.SignData(data.ToArray(), HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
#pragma warning restore CA5350

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString("ssh-rsa").WriteString(value).ToArray());
	}

	private static SshPublicKey Blob(RSA key)
	{
		RSAParameters values = key.ExportParameters(includePrivateParameters: false);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(new BigInteger(values.Exponent!, isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(values.Modulus!, isUnsigned: true, isBigEndian: true))
			.ToArray();

		return new SshPublicKey { KeyType = "ssh-rsa", Blob = blob };
	}
}

/// <summary>A plain <c>ssh-dss</c> signer, for the legacy certificate name.</summary>
internal sealed class DsaSigner(DSA key) : ISshSigner
{
	public SshPublicKey PublicKey { get; } = new() { KeyType = "ssh-dss", Blob = Blob(key) };

	public IReadOnlyList<string> Algorithms { get; } = ["ssh-dss"];

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
#pragma warning disable CA5350 // ssh-dss signs with SHA-1 by definition.
		byte[] pair = key.SignData(data.ToArray(), HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
#pragma warning restore CA5350

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString("ssh-dss").WriteString(pair).ToArray());
	}

	private static byte[] Blob(DSA key)
	{
		DSAParameters values = key.ExportParameters(includePrivateParameters: false);
		PeerDataWriter writer = new PeerDataWriter().WriteString("ssh-dss");

		foreach (byte[] value in (byte[][])[values.P!, values.Q!, values.G!, values.Y!])
		{
			writer.WriteMpint(new BigInteger(value, isUnsigned: true, isBigEndian: true));
		}

		return writer.ToArray();
	}
}
