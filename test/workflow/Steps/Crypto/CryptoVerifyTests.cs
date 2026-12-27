// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary><c>Crypto/Verify</c>: signatures made by OpenSSL, the key rules and the input limit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoVerifyTests
{
	// Every signature below is over this text. OpenSSL 3.5 made the keys and the signatures ("openssl dgst -sign", PSS with a salt as long as the
	// digest), and the ECDSA ones were rewritten from DER to the two numbers side by side. The private keys were not kept.
	private const string DATA = "the quick brown fox jumps over the lazy dog";
	private const string RSA_PUBLIC =
		"-----BEGIN PUBLIC KEY-----\n" +
		"MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAq/Jz3dOfbJBpXfgcOLkN\n" +
		"Yh8vMBoFuyqJDSNApCc/yrLoK/yPdrqFhE2ierMp3tfh2p/IE54pDFD6S3H/h95D\n" +
		"KxQ0cunquRVm24NQqqcxptfBFj8m6hpBXXgDGcJX/IP6NeinYm8CvAEiNZJZMGsi\n" +
		"z5V3uwlS9icXx3dgc8tcnMAeMquLVawy5RyQsXwjteVXZ73mx1xS89E4PMraQ3/N\n" +
		"y861jWsnn/E7u3bZttTVbljDSL5MrPZXHAtgzauFoOjlXMzP3rvUybeWkKiuSPLp\n" +
		"5zwAM8xZwdhmoPfjLHHnfkI/s9CZQFSlDgD7K08GQnzOIG6mmFyf++fs+OfRmaLD\n" +
		"pwIDAQAB\n" +
		"-----END PUBLIC KEY-----\n";
	private const string P256_PUBLIC =
		"-----BEGIN PUBLIC KEY-----\n" +
		"MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEPizPq2mOa/vrLWPzG4u+ON99V9FN\n" +
		"qiJCDujlkYRLfufRr32qwE5+RsD4djSjJPxX9EDtFStfvWR9Phx92n/v2Q==\n" +
		"-----END PUBLIC KEY-----\n";
	private const string P384_PUBLIC =
		"-----BEGIN PUBLIC KEY-----\n" +
		"MHYwEAYHKoZIzj0CAQYFK4EEACIDYgAEfZkOG/eKHjR8WFfCUP4d4BRxdnMa+Yy1\n" +
		"qjTUDCIDguVcx6kVT3j2Tof1uoW4YFn9OVVFe4K9dkgh4tUs3KRHBOebAkkYQpRx\n" +
		"uPapQu5c6W+/6mxwQMeowpE1suoIxUtI\n" +
		"-----END PUBLIC KEY-----\n";
	private const string RS256 = "htkxb47MEFAozeXz1ZkjstvPcnebfQ/VqUeh/yZOzrYiLGWa3XemEGdyONvlDciqKcVctRquM1r1a3sGRu14dx7FKC3tJrAvMPO2+evzNBea+NpKGOcTHleOJtKegTw7w77Y8+JS/Xfhc6Bx2x9D2Zu3SVcHgZZZSggv/FFgilfeAPpmyFAv1IWKhx5w1tD+6Pb+BQls0lSGiVsqfME4n2YU6XyaV267azyY2PYl2x7B0gMgY0vS7Icr3tk1k9tLAcHYmsFTr/mUHppvoZXoXjfaSClkUzHLUNCdDzDCVh2Sxdbb5dg3aLTATwHivRs/lDti6/47909fhccsd7Gjgw==";
	private const string PS256 = "aFV1UB75GYX6oqjvgkStp8L0vCwGL2pWat03CFNPL00EgsRaDK4Ij1fKrLYV1LkhrQxu2quLZoUQNrnQGPbthaAvEq886s4MZd5/LCx7fudmmY2i879eUXGt64OV8OqSiHNU01644z4oGp56sjP2gsJuyP8NJC+ybvS/3hPbNHA1P+Q91ixMF0PbLwAD2DoQL57x50zqgN1jUAqBS90kReG+bTNAYsGwbizt9sJ6o63rbZoWY3folG27EznOoEeuki9whJUtiXZ0QJ6ablunMPXBExXhREcWbhpmsKAh+EILuACIUWLdu83tUwJw+Vk41LF9hYj4BPZKnGY08nnEkA==";
	private const string ES256 = "tcZ60aAR6tLrc53bkyQtAbe4WKZr0OJzxNj59txTCAFugc/wei96kgIsxnBqLUH0quDc7iVYBD3XP71yIRd1WQ==";
	private const string ES384 = "K6vzZjG9uum8pP7ZcKNbAKOm4EVo2mvwfnxNM0I3NwTvtd5FoTW8H12wW3gW17j5XDcagbg6WYFqn4pNV6wfYnad7+t4mSZMN6oszMZxyEOlcgkY1sQJPWejuG+/vQ4z";

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Rs256, RSA_PUBLIC, RS256)]
	[InlineData(CryptoSignatureAlgorithm.Ps256, RSA_PUBLIC, PS256)]
	[InlineData(CryptoSignatureAlgorithm.Es256, P256_PUBLIC, ES256)]
	[InlineData(CryptoSignatureAlgorithm.Es384, P384_PUBLIC, ES384)]
	public async Task Verify_OpenSslSignature_IsValidForItsDataOnly(CryptoSignatureAlgorithm algorithm, string publicKey, string signature)
	{
		using CryptoStepsHost host = new(keys: ("public", CryptoKeyUsage.Verify, publicKey));

		CryptoVerifyResultV1 same = await host.Steps.VerifyV1Async(new("public", DATA, signature, algorithm), CryptoStepsHost.Token).ConfigureAwait(true);
		CryptoVerifyResultV1 other = await host.Steps.VerifyV1Async(new("public", DATA + ".", signature, algorithm), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.True(same.Valid);
		Assert.False(other.Valid);
	}

	[Theory]
	[InlineData(PS256)]
	[InlineData("AAAA")]
	[InlineData("not base64!")]
	[InlineData("")]
	public async Task Verify_WrongSignature_IsNotValid(string signature)
	{
		using CryptoStepsHost host = new(keys: ("public", CryptoKeyUsage.Verify, RSA_PUBLIC));

		CryptoVerifyResultV1 result = await host.Steps.VerifyV1Async(new("public", DATA, signature, CryptoSignatureAlgorithm.Rs256), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.False(result.Valid);
	}

	[Theory]
	[InlineData(CryptoSignatureAlgorithm.Es256, RSA_PUBLIC)]
	[InlineData(CryptoSignatureAlgorithm.Rs256, P256_PUBLIC)]
	[InlineData(CryptoSignatureAlgorithm.Ps256, P256_PUBLIC)]
	[InlineData(CryptoSignatureAlgorithm.Es256, P384_PUBLIC)]
	[InlineData(CryptoSignatureAlgorithm.Es384, P256_PUBLIC)]
	[InlineData(CryptoSignatureAlgorithm.Rs256, "not a PEM key")]
	public async Task Verify_KeyThatDoesNotFitTheAlgorithm_Fails(CryptoSignatureAlgorithm algorithm, string publicKey)
	{
		using CryptoStepsHost host = new(keys: ("public", CryptoKeyUsage.Verify, publicKey));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.VerifyV1Async(new("public", DATA, RS256, algorithm), CryptoStepsHost.Token)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("absent", CryptoKeyUsage.Verify)]
	[InlineData("public", CryptoKeyUsage.Sign)]
	[InlineData("public", CryptoKeyUsage.Mac)]
	public async Task Verify_UnknownKeyOrWrongUsage_Fails(string requested, CryptoKeyUsage usage)
	{
		using CryptoStepsHost host = new(keys: ("public", usage, RSA_PUBLIC));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.VerifyV1Async(new(requested, DATA, RS256, CryptoSignatureAlgorithm.Rs256), CryptoStepsHost.Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Verify_DataPastTheLimit_Fails()
	{
		using CryptoStepsHost host = new(maxInputBytes: 4, keys: ("public", CryptoKeyUsage.Verify, RSA_PUBLIC));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.VerifyV1Async(new("public", DATA, RS256, CryptoSignatureAlgorithm.Rs256), CryptoStepsHost.Token)).ConfigureAwait(true);
	}
}
