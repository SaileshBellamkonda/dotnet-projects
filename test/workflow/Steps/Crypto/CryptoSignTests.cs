// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary><c>Crypto/Sign</c>: each signature is checked with the base library, with keys made for the test run.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoSignTests
{
	private const string DATA = "the quick brown fox jumps over the lazy dog";

	private static CancellationToken Token => CryptoStepsHost.Token;

	// RS256 is deterministic, so the base library gives the very same bytes
	[Fact]
	public async Task Sign_Rs256_GivesTheSignatureOfTheBaseLibrary()
	{
		using RSA rsa = RSA.Create(2048);
		using CryptoStepsHost host = new(keys: ("private", CryptoKeyUsage.Sign, rsa.ExportPkcs8PrivateKeyPem()));

		CryptoSignResultV1 result = await host.Steps.SignV1Async(new("private", DATA, CryptoSignatureAlgorithm.Rs256), Token).ConfigureAwait(true);

		Assert.Equal(Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(DATA), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)), result.Signature);
	}

	[Fact]
	public async Task Sign_Ps256_IsAcceptedByTheBaseLibrary()
	{
		using RSA rsa = RSA.Create(2048);
		using CryptoStepsHost host = new(keys: ("private", CryptoKeyUsage.Sign, rsa.ExportRSAPrivateKeyPem()));

		CryptoSignResultV1 result = await host.Steps.SignV1Async(new("private", DATA, CryptoSignatureAlgorithm.Ps256), Token).ConfigureAwait(true);

		Assert.True(rsa.VerifyData(Encoding.UTF8.GetBytes(DATA), Convert.FromBase64String(result.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
	}

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Es256, "1.2.840.10045.3.1.7", "SHA256", 64)]
	[InlineData(CryptoSignatureAlgorithm.Es384, "1.3.132.0.34", "SHA384", 96)]
	public async Task Sign_Ecdsa_IsAcceptedByTheBaseLibrary(CryptoSignatureAlgorithm algorithm, string curve, string hash, int length)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.CreateFromValue(curve));
		using CryptoStepsHost host = new(keys: ("private", CryptoKeyUsage.Sign, ecdsa.ExportECPrivateKeyPem()));

		CryptoSignResultV1 result = await host.Steps.SignV1Async(
			new("private", DATA, algorithm, OutputEncoding: CryptoOutputEncoding.Hex), Token).ConfigureAwait(true);

		byte[] signature = Convert.FromHexString(result.Signature);
		Assert.Equal(length, signature.Length);
		Assert.True(ecdsa.VerifyData(Encoding.UTF8.GetBytes(DATA), signature, new HashAlgorithmName(hash)));
	}

	[Theory]
	[InlineData("absent", CryptoKeyUsage.Sign)]
	[InlineData("private", CryptoKeyUsage.Verify)]
	[InlineData("private", CryptoKeyUsage.Mac)]
	public async Task Sign_UnknownKeyOrWrongUsage_FailsAlsoWithAPrivateKey(string requested, CryptoKeyUsage usage)
	{
		using RSA rsa = RSA.Create(2048);
		using CryptoStepsHost host = new(keys: ("private", usage, rsa.ExportPkcs8PrivateKeyPem()));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new(requested, DATA, CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Es256, null)]
	[InlineData(CryptoSignatureAlgorithm.Rs256, "1.2.840.10045.3.1.7")]
	[InlineData(CryptoSignatureAlgorithm.Ps256, "1.2.840.10045.3.1.7")]
	[InlineData(CryptoSignatureAlgorithm.Es256, "1.3.132.0.34")]
	[InlineData(CryptoSignatureAlgorithm.Es384, "1.2.840.10045.3.1.7")]
	public async Task Sign_KeyThatDoesNotFitTheAlgorithm_Fails(CryptoSignatureAlgorithm algorithm, string? curve)
	{
		using CryptoStepsHost host = new(keys: ("private", CryptoKeyUsage.Sign, PrivateKey(curve)));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new("private", DATA, algorithm), Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Sign_ValueThatIsNoKey_FailsWithoutNamingIt()
	{
		using CryptoStepsHost host = new(keys: ("private", CryptoKeyUsage.Sign, "not-a-pem-key-7f3a"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new("private", DATA, CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);

		Assert.DoesNotContain("not-a-pem-key-7f3a", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Sign_DataPastTheLimit_Fails()
	{
		using CryptoStepsHost host = new(maxInputBytes: 4, keys: ("private", CryptoKeyUsage.Sign, PrivateKey(null)));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.SignV1Async(new("private", DATA, CryptoSignatureAlgorithm.Rs256), Token)).ConfigureAwait(true);
	}

	// An RSA key without a curve, otherwise an ECDSA key on it
	private static string PrivateKey(string? curve)
	{
		if (curve is null)
		{
			using RSA rsa = RSA.Create(2048);
			return rsa.ExportPkcs8PrivateKeyPem();
		}

		using ECDsa ecdsa = ECDsa.Create(ECCurve.CreateFromValue(curve));
		return ecdsa.ExportPkcs8PrivateKeyPem();
	}
}
