// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// A test key in the forms of the agent protocol, made and checked with .NET alone (RFC 9987 sections 5.2 and 5.6).
/// </summary>
internal sealed class WireKey
{
	private static readonly Lazy<WireKey> RsaKey = new(CreateRsa);

	private readonly Action<PeerDataWriter> _privateFields;
	private readonly Func<byte[], byte[], string, bool> _verify;

	private WireKey(string type, byte[] blob, Action<PeerDataWriter> privateFields, Func<byte[], byte[], string, bool> verify)
	{
		Type = type;
		Blob = blob;
		_privateFields = privateFields;
		_verify = verify;
	}

	/// <summary>Gets an RSA 3072 key, the same one for every test.</summary>
	public static WireKey Rsa => RsaKey.Value;

	public string Type { get; }

	/// <summary>Gets the public key blob.</summary>
	public byte[] Blob { get; }

	/// <summary>Writes the contents of an add request: type, key data and comment.</summary>
	public PeerDataWriter Add(string comment)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteString(Type);
		_privateFields(writer);

		return writer.WriteString(comment);
	}

	/// <summary>Writes the contents of a sign request.</summary>
	public PeerDataWriter Sign(byte[] data, uint flags = 0) => new PeerDataWriter().WriteString(Blob).WriteString(data).WriteUInt32(flags);

	/// <summary>Returns the algorithm of the signature of a sign response, which has to verify.</summary>
	public string Verify(AgentMessage response, byte[] data)
	{
		Assert.Equal(AgentNumbers.SIGN_RESPONSE, response.Type);
		PeerDataReader signature = new(new PeerDataReader(response.Contents).ReadString());
		string algorithm = signature.ReadText();
		Assert.True(_verify(signature.ReadString().ToArray(), data, algorithm), $"The {algorithm} signature does not verify.");

		return algorithm;
	}

	/// <summary>Makes an ECDSA key on nistp256, nistp384 or nistp521.</summary>
	/// <param name="bits">256, 384 or 521.</param>
	public static WireKey Ecdsa(int bits = 256) => Ecdsa(bits, out _);

	/// <summary>Makes an ECDSA key whose add request carries the private value of another.</summary>
	public static WireKey MismatchedEcdsa()
	{
		WireKey shown = Ecdsa(256, out ECParameters first);
		_ = Ecdsa(256, out ECParameters other);

		return new WireKey(shown.Type, shown.Blob, writer => writer.WriteString("nistp256").WriteString(Point(first)).WriteMpint(Number(other.D!)), shown._verify);
	}

	/// <summary>Makes a DSA key, which only the legacy algorithms accept.</summary>
	public static WireKey Dsa()
	{
		using DSA dsa = DSA.Create(1024);
		DSAParameters parameters = dsa.ExportParameters(includePrivateParameters: true);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-dss")
			.WriteMpint(Number(parameters.P!))
			.WriteMpint(Number(parameters.Q!))
			.WriteMpint(Number(parameters.G!))
			.WriteMpint(Number(parameters.Y!))
			.ToArray();

		return new WireKey(
			"ssh-dss",
			blob,
			writer => writer
				.WriteMpint(Number(parameters.P!))
				.WriteMpint(Number(parameters.Q!))
				.WriteMpint(Number(parameters.G!))
				.WriteMpint(Number(parameters.Y!))
				.WriteMpint(Number(parameters.X!)),
			static (_, _, _) => false);
	}

	private static WireKey Ecdsa(int bits, out ECParameters parameters)
	{
		(ECCurve curve, HashAlgorithmName hash) = bits switch
		{
			256 => (ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256),
			384 => (ECCurve.NamedCurves.nistP384, HashAlgorithmName.SHA384),
			_ => (ECCurve.NamedCurves.nistP521, HashAlgorithmName.SHA512),
		};
		string curveName = $"nistp{bits}";
		string type = $"ecdsa-sha2-{curveName}";

		using ECDsa ecdsa = ECDsa.Create(curve);
		ECParameters exported = ecdsa.ExportParameters(includePrivateParameters: true);
		parameters = exported;
		byte[] blob = new PeerDataWriter().WriteString(type).WriteString(curveName).WriteString(Point(exported)).ToArray();

		return new WireKey(
			type,
			blob,
			writer => writer.WriteString(curveName).WriteString(Point(exported)).WriteMpint(Number(exported.D!)),
			(signature, data, algorithm) =>
			{
				if (algorithm != type)
				{
					return false;
				}

				PeerDataReader pair = new(signature);
				byte[] r = Unsigned(pair.ReadString());
				byte[] s = Unsigned(pair.ReadString());
				int size = exported.Q.X!.Length;
				byte[] fixedSize = new byte[2 * size];
				r.CopyTo(fixedSize, size - r.Length);
				s.CopyTo(fixedSize, (2 * size) - s.Length);
				using ECDsa verifier = ECDsa.Create(new ECParameters { Curve = curve, Q = exported.Q });

				return verifier.VerifyData(data, fixedSize, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
			});
	}

	private static WireKey CreateRsa()
	{
		using RSA rsa = RSA.Create(3072);
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: true);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(Number(parameters.Exponent!))
			.WriteMpint(Number(parameters.Modulus!))
			.ToArray();

		return new WireKey(
			"ssh-rsa",
			blob,
			writer => writer
				.WriteMpint(Number(parameters.Modulus!))
				.WriteMpint(Number(parameters.Exponent!))
				.WriteMpint(Number(parameters.D!))
				.WriteMpint(Number(parameters.InverseQ!))
				.WriteMpint(Number(parameters.P!))
				.WriteMpint(Number(parameters.Q!)),
			(signature, data, algorithm) =>
			{
				HashAlgorithmName hash = algorithm switch
				{
					"rsa-sha2-256" => HashAlgorithmName.SHA256,
					"rsa-sha2-512" => HashAlgorithmName.SHA512,
					_ => HashAlgorithmName.SHA1,
				};
				using RSA verifier = RSA.Create(new RSAParameters { Exponent = parameters.Exponent, Modulus = parameters.Modulus });

				return verifier.VerifyData(data, signature, hash, RSASignaturePadding.Pkcs1);
			});
	}

	private static BigInteger Number(byte[] magnitude) => new(magnitude, isUnsigned: true, isBigEndian: true);

	private static byte[] Unsigned(ReadOnlyMemory<byte> mpint) =>
		new BigInteger(mpint.Span, isUnsigned: false, isBigEndian: true).ToByteArray(isUnsigned: true, isBigEndian: true);

	private static byte[] Point(ECParameters parameters) => [4, .. parameters.Q.X!, .. parameters.Q.Y!];
}
