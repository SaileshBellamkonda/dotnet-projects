// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary><c>Crypto/Hmac</c> and <c>Crypto/VerifyHmac</c>: the vectors of RFC 4231, the key rules and the input limit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoHmacTests
{
	// Test case 2 of RFC 4231: a text key and text data
	private const string KEY = "Jefe";
	private const string DATA = "what do ya want for nothing?";
	private const string MAC = "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843";

	[Theory]
	[InlineData(CryptoHashAlgorithm.Sha256, "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843")]
	[InlineData(CryptoHashAlgorithm.Sha384, "af45d2e376484031617f78d2b58a6b1b9c7ef464f5a01b47e42ec3736322445e8e2240ca5e69e2c78b3239ecfab21649")]
	[InlineData(CryptoHashAlgorithm.Sha512, "164b7a7bfcf819e2e395fbe73b56e0a387bd64222e831fd610270cd7ea2505549758bf75c05a994a6d034f65f8f0e6fdcaeab1a34d4a6b4b636e070a38bce737")]
	public async Task Hmac_Rfc4231Case2_MatchesTheVector(CryptoHashAlgorithm algorithm, string expected)
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, KEY));

		CryptoHmacResultV1 result = await host.Steps.HmacV1Async(new("mac", DATA, algorithm, OutputEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.Equal(expected, result.Mac);
	}

	// Test case 1 of RFC 4231: a key of twenty 0x0b bytes over "Hi There", given here as Base64
	[Fact]
	public async Task Hmac_Rfc4231Case1_MatchesTheVector()
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, new string('\u000b', 20)));

		CryptoHmacResultV1 result = await host.Steps.HmacV1Async(
			new("mac", "SGkgVGhlcmU=", DataEncoding: CryptoDataEncoding.Base64, OutputEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.Equal("b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7", result.Mac);
	}

	[Theory]
	[InlineData(CryptoHashAlgorithm.Sha256, "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843")]
	[InlineData(CryptoHashAlgorithm.Sha384, "af45d2e376484031617f78d2b58a6b1b9c7ef464f5a01b47e42ec3736322445e8e2240ca5e69e2c78b3239ecfab21649")]
	[InlineData(CryptoHashAlgorithm.Sha512, "164b7a7bfcf819e2e395fbe73b56e0a387bd64222e831fd610270cd7ea2505549758bf75c05a994a6d034f65f8f0e6fdcaeab1a34d4a6b4b636e070a38bce737")]
	public async Task VerifyHmac_TheVector_IsValid(CryptoHashAlgorithm algorithm, string mac)
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, KEY));

		CryptoVerifyResultV1 result = await host.Steps.VerifyHmacV1Async(new("mac", DATA, mac, algorithm, MacEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.True(result.Valid);
	}

	[Theory]
	[InlineData(MAC, DATA, true)]
	[InlineData("5BDCC146BF60754E6A042426089575C75A003F089D2739839DEC58B964EC3843", DATA, true)]
	[InlineData("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3844", DATA, false)]
	[InlineData("5bdcc146bf60754e6a042426089575c7", DATA, false)]
	[InlineData("not hexadecimal", DATA, false)]
	[InlineData("", DATA, false)]
	[InlineData(MAC, "what do ya want for nothing!", false)]
	public async Task VerifyHmac_SaysWhetherTheCodeFits(string mac, string data, bool valid)
	{
		using CryptoStepsHost host = new(keys: ("mac", CryptoKeyUsage.Mac, KEY));

		CryptoVerifyResultV1 result = await host.Steps.VerifyHmacV1Async(new("mac", data, mac, MacEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.Equal(valid, result.Valid);
	}

	[Theory]
	[InlineData("absent", CryptoKeyUsage.Mac, KEY)]
	[InlineData("MAC", CryptoKeyUsage.Mac, KEY)]
	[InlineData("mac", CryptoKeyUsage.Sign, KEY)]
	[InlineData("mac", CryptoKeyUsage.Verify, KEY)]
	[InlineData("mac", CryptoKeyUsage.Mac, null)]
	[InlineData("mac", CryptoKeyUsage.Mac, "")]
	public async Task Hmac_KeyThatCannotBeUsed_FailsWithoutNamingItsValue(string requested, CryptoKeyUsage usage, string? value)
	{
		using CryptoStepsHost host = new(keys: ("mac", usage, value));

		StepFailureException made = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.HmacV1Async(new(requested, DATA), CryptoStepsHost.Token)).ConfigureAwait(true);
		StepFailureException checkedCode = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.VerifyHmacV1Async(new(requested, DATA, MAC, MacEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token)).ConfigureAwait(true);

		Assert.DoesNotContain(KEY, made.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(KEY, checkedCode.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Hmac_DataPastTheLimit_Fails()
	{
		using CryptoStepsHost host = new(maxInputBytes: 4, keys: ("mac", CryptoKeyUsage.Mac, KEY));

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.HmacV1Async(new("mac", "12345"), CryptoStepsHost.Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.VerifyHmacV1Async(new("mac", "12345", MAC), CryptoStepsHost.Token)).ConfigureAwait(true);
	}
}
