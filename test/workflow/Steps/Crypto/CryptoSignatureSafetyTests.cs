// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The keys that <c>Crypto/Sign</c> and <c>Crypto/Verify</c> refuse, and what their failures leave out.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoSignatureSafetyTests
{
	private const string DATA = "data";

	private static CancellationToken Token => CryptoStepsHost.Token;

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Rs256, null, CryptoOutputEncoding.Base64)]
	[InlineData(CryptoSignatureAlgorithm.Ps256, null, CryptoOutputEncoding.Base64Url)]
	[InlineData(CryptoSignatureAlgorithm.Es256, "1.2.840.10045.3.1.7", CryptoOutputEncoding.Base64Url)]
	[InlineData(CryptoSignatureAlgorithm.Es384, "1.3.132.0.34", CryptoOutputEncoding.Hex)]
	public async Task Verify_WhatSignMade_IsValid(CryptoSignatureAlgorithm algorithm, string? curve, CryptoOutputEncoding encoding)
	{
		(string privateKey, string publicKey) = Keys(curve);
		using CryptoStepsHost signing = new(keys: ("key", CryptoKeyUsage.Sign, privateKey));
		using CryptoStepsHost checking = new(keys: ("key", CryptoKeyUsage.Verify, publicKey));

		CryptoSignResultV1 signed = await signing.Steps.SignV1Async(new("key", DATA, algorithm, OutputEncoding: encoding), Token).ConfigureAwait(true);
		CryptoVerifyResultV1 result = await checking.Steps.VerifyV1Async(new("key", DATA, signed.Signature, algorithm, SignatureEncoding: encoding), Token).ConfigureAwait(true);

		Assert.True(result.Valid);
	}

	// A host that only verifies has no reason to hold a private key, so one is refused and not quietly used for its public half
	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Rs256, null)]
	[InlineData(CryptoSignatureAlgorithm.Es256, "1.2.840.10045.3.1.7")]
	public async Task Verify_PrivateKey_Fails(CryptoSignatureAlgorithm algorithm, string? curve)
	{
		(string privateKey, _) = Keys(curve);
		using CryptoStepsHost host = new(keys: ("key", CryptoKeyUsage.Verify, privateKey));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.VerifyV1Async(new("key", DATA, "AAAA", algorithm), Token)).ConfigureAwait(true);

		AssertHoldsNoKey(failure, privateKey);
	}

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Rs256, null)]
	[InlineData(CryptoSignatureAlgorithm.Es256, "1.2.840.10045.3.1.7")]
	public async Task Sign_PublicKey_Fails(CryptoSignatureAlgorithm algorithm, string? curve)
	{
		(_, string publicKey) = Keys(curve);
		using CryptoStepsHost host = new(keys: ("key", CryptoKeyUsage.Sign, publicKey));

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.SignV1Async(new("key", DATA, algorithm), Token)).ConfigureAwait(true);
	}

	// RFC 7518 asks for 2048 bits or more for RS256 and PS256
	[Fact]
	public async Task Sign_ShortRsaKey_Fails()
	{
		using RSA rsa = RSA.Create(1024);
		using CryptoStepsHost signing = new(keys: ("key", CryptoKeyUsage.Sign, rsa.ExportPkcs8PrivateKeyPem()));
		using CryptoStepsHost checking = new(keys: ("key", CryptoKeyUsage.Verify, rsa.ExportSubjectPublicKeyInfoPem()));

		await Assert.ThrowsAsync<StepFailureException>(
			() => signing.Steps.SignV1Async(new("key", DATA, CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(
			() => checking.Steps.VerifyV1Async(new("key", DATA, "AAAA", CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);
	}

	// secp256k1 has 256 bits too, so the size of a key does not say which curve it is on
	[Fact]
	public async Task Sign_OtherCurveOfTheSameSize_Fails()
	{
		(string privateKey, _) = Keys("1.3.132.0.10");
		using CryptoStepsHost host = new(keys: ("key", CryptoKeyUsage.Sign, privateKey));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new("key", DATA, CryptoSignatureAlgorithm.Es256), Token)).ConfigureAwait(true);

		AssertHoldsNoKey(failure, privateKey);
	}

	[Fact]
	public async Task Sign_EncryptedKey_Fails()
	{
		using RSA rsa = RSA.Create(2048);
		string encrypted = rsa.ExportEncryptedPkcs8PrivateKeyPem("password", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));
		using CryptoStepsHost host = new(keys: ("key", CryptoKeyUsage.Sign, encrypted));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new("key", DATA, CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);

		AssertHoldsNoKey(failure, encrypted);
	}

	// An RSA key without a curve, otherwise an ECDSA key on it
	private static (string Private, string Public) Keys(string? curve)
	{
		if (curve is null)
		{
			using RSA rsa = RSA.Create(2048);
			return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
		}

		using ECDsa ecdsa = ECDsa.Create(ECCurve.CreateFromValue(curve));
		return (ecdsa.ExportPkcs8PrivateKeyPem(), ecdsa.ExportSubjectPublicKeyInfoPem());
	}

	// No line of the key, the PEM labels aside
	private static void AssertHoldsNoKey(StepFailureException failure, string pem)
	{
		string text = failure.ToString();
		Assert.Null(failure.InnerException);
		Assert.All(
			pem.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static line => !line.StartsWith("-----", StringComparison.Ordinal)),
			line => Assert.DoesNotContain(line.Trim(), text, StringComparison.Ordinal));
	}
}
