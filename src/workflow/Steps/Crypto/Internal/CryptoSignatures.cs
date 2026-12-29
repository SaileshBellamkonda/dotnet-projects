// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Crypto.Internal;

/// <summary>Signs and checks data with PEM keys. A key is imported for one call and disposed with it.</summary>
internal static class CryptoSignatures
{
	// Every label of a private key ends with this, also the one of an encrypted key
	private const string PRIVATE_MARKER = "PRIVATE KEY-----";

	private const int MIN_RSA_BITS = 2048;

	private const DSASignatureFormat FORMAT = DSASignatureFormat.IeeeP1363FixedFieldConcatenation;

	/// <summary>Gets what an algorithm asks of a key and of the base library.</summary>
	/// <param name="algorithm">The algorithm of a request.</param>
	/// <returns>The <see cref="Scheme"/>.</returns>
	/// <exception cref="StepFailureException">The algorithm is unknown.</exception>
	public static Scheme SchemeOf(CryptoSignatureAlgorithm algorithm) => algorithm switch
	{
		CryptoSignatureAlgorithm.Rs256 => new(algorithm, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1, null),
		CryptoSignatureAlgorithm.Ps256 => new(algorithm, HashAlgorithmName.SHA256, RSASignaturePadding.Pss, null),
		CryptoSignatureAlgorithm.Es256 => new(algorithm, HashAlgorithmName.SHA256, null, new Curve("1.2.840.10045.3.1.7", "nistP256", "ECDSA_P256", 32)),
		CryptoSignatureAlgorithm.Es384 => new(algorithm, HashAlgorithmName.SHA384, null, new Curve("1.3.132.0.34", "nistP384", "ECDSA_P384", 48)),
		_ => throw Refusal.Because("The algorithm is not one that the Crypto steps know."),
	};

	/// <summary>Signs data with a private key.</summary>
	/// <param name="scheme">The algorithm.</param>
	/// <param name="name">The configured name of the key.</param>
	/// <param name="pem">The private key in PEM.</param>
	/// <param name="data">The data.</param>
	/// <returns>The signature.</returns>
	/// <exception cref="StepFailureException">The text is not a private key that fits the algorithm.</exception>
	public static byte[] Sign(Scheme scheme, string name, string pem, byte[] data)
	{
		if (!pem.Contains(PRIVATE_MARKER, StringComparison.Ordinal))
		{
			throw Refusal.Because($"The key '{name}' does not hold a private key in PEM.");
		}

		if (scheme.Curve is { } curve)
		{
			using ECDsa ecdsa = ImportEcdsa(scheme, curve, name, pem);
			return ecdsa.SignData(data, scheme.Hash, FORMAT);
		}

		using RSA rsa = ImportRsa(scheme, name, pem);
		return rsa.SignData(data, scheme.Hash, scheme.Padding!);
	}

	/// <summary>Checks a signature with a public key.</summary>
	/// <param name="scheme">The algorithm.</param>
	/// <param name="name">The configured name of the key.</param>
	/// <param name="pem">The public key in PEM.</param>
	/// <param name="data">The data.</param>
	/// <param name="signature">The text of the signature.</param>
	/// <param name="encoding">How the signature is written.</param>
	/// <returns><see langword="false"/> when the signature cannot be read or does not fit the data and the key.</returns>
	/// <exception cref="StepFailureException">The text is not a public key that fits the algorithm, or the encoding is unknown.</exception>
	public static bool Verify(Scheme scheme, string name, string pem, byte[] data, string? signature, CryptoOutputEncoding encoding)
	{
		// The public half of a private key would verify too, but a host that only verifies must not hold a key that signs
		if (pem.Contains(PRIVATE_MARKER, StringComparison.Ordinal))
		{
			throw Refusal.Because($"The key '{name}' holds a private key; a Verify key is a public key in PEM.");
		}

		if (scheme.Curve is { } curve)
		{
			using ECDsa ecdsa = ImportEcdsa(scheme, curve, name, pem);
			byte[] pair = new byte[2 * curve.Bytes];
			return CryptoCodec.TryRead(signature, encoding, pair, out int count)
				&& ecdsa.VerifyData(data, pair.AsSpan(0, count), scheme.Hash, FORMAT);
		}

		using RSA rsa = ImportRsa(scheme, name, pem);
		byte[] value = new byte[(rsa.KeySize + 7) / 8];
		return CryptoCodec.TryRead(signature, encoding, value, out int written)
			&& rsa.VerifyData(data, value.AsSpan(0, written), scheme.Hash, scheme.Padding!);
	}

	private static RSA ImportRsa(Scheme scheme, string name, string pem)
	{
		RSA rsa = RSA.Create();
		try
		{
			Import(rsa, scheme, name, pem);
			return rsa.KeySize < MIN_RSA_BITS
				? throw Refusal.Because($"The key '{name}' is shorter than {MIN_RSA_BITS} bits.")
				: rsa;
		}
		catch
		{
			rsa.Dispose();
			throw;
		}
	}

	private static ECDsa ImportEcdsa(Scheme scheme, Curve expected, string name, string pem)
	{
		ECDsa ecdsa = ECDsa.Create();
		try
		{
			Import(ecdsa, scheme, name, pem);

			// The public part names the curve. Windows can give the name of a curve without its number.
			ECCurve curve = ecdsa.ExportParameters(includePrivateParameters: false).Curve;
			return curve.IsNamed && (curve.Oid.Value == expected.Oid || curve.Oid.FriendlyName == expected.Name || curve.Oid.FriendlyName == expected.WindowsName)
				? ecdsa
				: throw DoesNotFit(scheme, name);
		}
		catch
		{
			ecdsa.Dispose();
			throw;
		}
	}

	private static void Import(AsymmetricAlgorithm key, Scheme scheme, string name, string pem)
	{
		try
		{
			key.ImportFromPem(pem);
		}
		catch (Exception exception) when (exception is ArgumentException or CryptographicException or PlatformNotSupportedException)
		{
			// The exception is about the key, so it is not kept
			throw DoesNotFit(scheme, name);
		}
	}

	private static StepFailureException DoesNotFit(Scheme scheme, string name)
		=> Refusal.Because($"The key '{name}' cannot be used for {scheme.Algorithm}: it is not an unencrypted PEM key of the type and curve of the algorithm.");

	/// <summary>What one algorithm asks for.</summary>
	/// <param name="Algorithm">The algorithm.</param>
	/// <param name="Hash">The hash of the data.</param>
	/// <param name="Padding">The padding of an RSA signature, or <see langword="null"/> for ECDSA.</param>
	/// <param name="Curve">The curve of an ECDSA key, or <see langword="null"/> for RSA.</param>
	internal sealed record Scheme(CryptoSignatureAlgorithm Algorithm, HashAlgorithmName Hash, RSASignaturePadding? Padding, Curve? Curve);

	/// <summary>A named curve.</summary>
	/// <param name="Oid">The object identifier.</param>
	/// <param name="Name">The name of the curve.</param>
	/// <param name="WindowsName">The name Windows gives the curve.</param>
	/// <param name="Bytes">The bytes of one number of a signature.</param>
	internal sealed record Curve(string Oid, string Name, string WindowsName, int Bytes);
}
