// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>A key pair of the platform, encoded by hand so that the tests do not lean on what they test.</summary>
internal sealed class SubjectKey : IDisposable
{
	private readonly RSA? _rsa;
	private readonly ECDsa? _ecdsa;
	private readonly DSA? _dsa;
	private readonly string _curve = string.Empty;

	private SubjectKey(RSA? rsa, ECDsa? ecdsa, DSA? dsa)
	{
		_rsa = rsa;
		_ecdsa = ecdsa;
		_dsa = dsa;

		if (ecdsa is not null)
		{
			_curve = string.Create(CultureInfo.InvariantCulture, $"nistp{ecdsa.KeySize}");
		}
	}

	/// <summary>Gets the plain key type.</summary>
	public string PlainName => _rsa is not null ? "ssh-rsa" : _dsa is not null ? "ssh-dss" : "ecdsa-sha2-" + _curve;

	public static SubjectKey Rsa(int bits = 3072) => new(RSA.Create(bits), null, null);

	public static SubjectKey Ecdsa(int bits = 256) => new(null, ECDsa.Create(bits switch
	{
		384 => ECCurve.NamedCurves.nistP384,
		521 => ECCurve.NamedCurves.nistP521,
		_ => ECCurve.NamedCurves.nistP256,
	}), null);

	[SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "The test needs a DSA certificate to see it refused.")]
	public static SubjectKey Dsa() => new(null, null, DSA.Create(1024));

	/// <summary>Writes the public fields as a certificate holds them.</summary>
	public void WritePublicFields(PeerDataWriter writer)
	{
		if (_rsa is not null)
		{
			RSAParameters rsa = _rsa.ExportParameters(false);
			writer.WriteMpint(Integer(rsa.Exponent!)).WriteMpint(Integer(rsa.Modulus!));
		}
		else if (_dsa is not null)
		{
			DSAParameters dsa = _dsa.ExportParameters(false);
			writer.WriteMpint(Integer(dsa.P!)).WriteMpint(Integer(dsa.Q!)).WriteMpint(Integer(dsa.G!)).WriteMpint(Integer(dsa.Y!));
		}
		else
		{
			ECPoint point = _ecdsa!.ExportParameters(false).Q;
			writer.WriteString(_curve).WriteString([4, .. point.X!, .. point.Y!]);
		}
	}

	public SshPublicKey PublicKey()
	{
		PeerDataWriter writer = new PeerDataWriter().WriteString(PlainName);
		WritePublicFields(writer);

		return new SshPublicKey { KeyType = PlainName, Blob = writer.ToArray() };
	}

	/// <summary>Makes the signature blob of <paramref name="algorithm"/>, a plain name.</summary>
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The test needs ssh-rsa and ssh-dss signatures to see them refused.")]
	[SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "The test needs a DSA signature to see it refused.")]
	public byte[] Sign(string algorithm, ReadOnlySpan<byte> data)
	{
		PeerDataWriter blob = new PeerDataWriter().WriteString(algorithm);

		if (_rsa is not null)
		{
			HashAlgorithmName hash = algorithm switch
			{
				"rsa-sha2-256" => HashAlgorithmName.SHA256,
				"rsa-sha2-512" => HashAlgorithmName.SHA512,
				_ => HashAlgorithmName.SHA1,
			};

			return blob.WriteString(_rsa.SignData(data, hash, RSASignaturePadding.Pkcs1)).ToArray();
		}

		if (_dsa is not null)
		{
			return blob.WriteString(_dsa.SignData(data.ToArray(), HashAlgorithmName.SHA1)).ToArray();
		}

		HashAlgorithmName curveHash = _ecdsa!.KeySize switch
		{
			256 => HashAlgorithmName.SHA256,
			384 => HashAlgorithmName.SHA384,
			_ => HashAlgorithmName.SHA512,
		};
		byte[] signature = _ecdsa.SignData(data, curveHash);
		byte[] pair = new PeerDataWriter()
			.WriteMpint(Integer(signature.AsSpan(0, signature.Length / 2)))
			.WriteMpint(Integer(signature.AsSpan(signature.Length / 2)))
			.ToArray();

		return blob.WriteString(pair).ToArray();
	}

	/// <summary>Gives the key to the library, which owns a copy of it.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns the copy.")]
	public ISshPrivateKey ToPrivateKey()
	{
		if (_rsa is not null)
		{
			return new SshRsaPrivateKey(RSA.Create(_rsa.ExportParameters(true)));
		}

		return new SshEcdsaPrivateKey(ECDsa.Create(_ecdsa!.ExportParameters(true)));
	}

	/// <summary>Writes the private fields of the certificate form, as the specification orders them.</summary>
	public void WritePrivateFields(PeerDataWriter writer)
	{
		if (_rsa is not null)
		{
			RSAParameters rsa = _rsa.ExportParameters(true);
			writer.WriteMpint(Integer(rsa.D!)).WriteMpint(Integer(rsa.InverseQ!)).WriteMpint(Integer(rsa.P!)).WriteMpint(Integer(rsa.Q!));
		}
		else
		{
			writer.WriteMpint(Integer(_ecdsa!.ExportParameters(true).D!));
		}
	}

	public void Dispose()
	{
		_rsa?.Dispose();
		_ecdsa?.Dispose();
		_dsa?.Dispose();
	}

	private static BigInteger Integer(ReadOnlySpan<byte> value) => new(value, isUnsigned: true, isBigEndian: true);
}
