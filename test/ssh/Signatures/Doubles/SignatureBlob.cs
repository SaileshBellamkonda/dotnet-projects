// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Signatures.Doubles;

/// <summary>A signature file built by hand, so that a test can put anything in any field.</summary>
internal sealed record SignatureBlob
{
	public uint Version { get; init; } = 1;

	public required SshPublicKey PublicKey { get; init; }

	public string Namespace { get; init; } = "file@example.com";

	/// <summary>Gets the namespace the signature is made over, when it differs from the one written.</summary>
	public string? SignedNamespace { get; init; }

	public byte[] Reserved { get; init; } = [];

	public string Hash { get; init; } = "sha512";

	/// <summary>Gets what signs the preimage and gives the signature blob.</summary>
	public required Func<byte[], byte[]> Sign { get; init; }

	/// <summary>Makes a signer of an nistp256 key.</summary>
	public static (SshPublicKey Key, Func<byte[], byte[]> Sign) Ecdsa(ECDsa key)
	{
		ECPoint point = key.ExportParameters(false).Q;
		byte[] blob = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString("nistp256").WriteString([4, .. point.X!, .. point.Y!]).ToArray();

		return (new SshPublicKey { KeyType = "ecdsa-sha2-nistp256", Blob = blob }, data =>
		{
			byte[] signature = key.SignData(data, HashAlgorithmName.SHA256);
			byte[] pair = new PeerDataWriter()
				.WriteMpint(new BigInteger(signature.AsSpan(0, 32), isUnsigned: true, isBigEndian: true))
				.WriteMpint(new BigInteger(signature.AsSpan(32), isUnsigned: true, isBigEndian: true))
				.ToArray();

			return new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString(pair).ToArray();
		}
		);
	}

	/// <summary>Makes an <c>ssh-rsa</c> signer, which signs with SHA-1.</summary>
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The test needs a correct ssh-rsa signature to see it rejected.")]
	public static (SshPublicKey Key, Func<byte[], byte[]> Sign) RsaSha1(RSA key)
	{
		RSAParameters parameters = key.ExportParameters(false);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(new BigInteger(parameters.Exponent!, isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(parameters.Modulus!, isUnsigned: true, isBigEndian: true))
			.ToArray();

		return (new SshPublicKey { KeyType = "ssh-rsa", Blob = blob }, data => new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteString(key.SignData(data, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1))
			.ToArray());
	}

	/// <summary>Wraps a blob in the armor.</summary>
	public static string Armor(byte[] blob)
	{
		StringBuilder text = new("-----BEGIN SSH SIGNATURE-----\n");
		string body = Convert.ToBase64String(blob);

		for (int offset = 0; offset < body.Length; offset += 76)
		{
			text.Append(body, offset, Math.Min(76, body.Length - offset)).Append('\n');
		}

		return text.Append("-----END SSH SIGNATURE-----\n").ToString();
	}

	/// <summary>Takes the armor off a file with LF line ends.</summary>
	public static byte[] Unarmor(string file) =>
		Convert.FromBase64String(string.Concat(file.Split('\n').Where(static line => !line.StartsWith('-'))));

	/// <summary>Gets the bytes the signature is made over.</summary>
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The test builds a file that names sha1 to see it rejected.")]
	public byte[] Preimage(byte[] message)
	{
		byte[] hashed = Hash switch
		{
			"sha1" => SHA1.HashData(message),
			"sha256" => SHA256.HashData(message),
			_ => SHA512.HashData(message),
		};

		return
		[
			.. "SSHSIG"u8,
			.. new PeerDataWriter().WriteString(SignedNamespace ?? Namespace).WriteString(Reserved).WriteString(Hash).WriteString(hashed).ToArray(),
		];
	}

	/// <summary>Builds the blob that signs <paramref name="message"/>.</summary>
	public byte[] Build(byte[] message) =>
	[
		.. "SSHSIG"u8,
		.. new PeerDataWriter()
			.WriteUInt32(Version)
			.WriteString(PublicKey.Blob.Span)
			.WriteString(Namespace)
			.WriteString(Reserved)
			.WriteString(Hash)
			.WriteString(Sign(Preimage(message)))
			.ToArray(),
	];
}
