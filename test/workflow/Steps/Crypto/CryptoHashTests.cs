// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary><c>Crypto/Hash</c>: digest vectors, the encodings and the input limit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoHashTests
{
	// The digests of "abc" in the examples of FIPS 180-4
	[Theory]
	[InlineData(CryptoHashAlgorithm.Sha256, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
	[InlineData(CryptoHashAlgorithm.Sha384, "cb00753f45a35e8bb5a03d699ac65007272c32ab0eded1631a8b605a43ff5bed8086072ba1e7cc2358baeca134c825a7")]
	[InlineData(CryptoHashAlgorithm.Sha512, "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
	public async Task Hash_Abc_MatchesThePublishedDigest(CryptoHashAlgorithm algorithm, string expected)
	{
		using CryptoStepsHost host = new();

		CryptoHashResultV1 result = await host.Steps.HashV1Async(new("abc", algorithm, OutputEncoding: CryptoOutputEncoding.Hex), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.Equal(expected, result.Digest);
	}

	// The same SHA-256 digest of "abc" written the three ways, with the data given as text and as Base64
	[Theory]
	[InlineData("abc", CryptoDataEncoding.Utf8, CryptoOutputEncoding.Base64, "ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=")]
	[InlineData("abc", CryptoDataEncoding.Utf8, CryptoOutputEncoding.Base64Url, "ungWv48Bz-pBQUDeXa4iI7ADYaOWF3qctBD_YfIAFa0")]
	[InlineData("YWJj", CryptoDataEncoding.Base64, CryptoOutputEncoding.Base64, "ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=")]
	public async Task Hash_Encodings_ReadAndWriteTheSameBytes(string data, CryptoDataEncoding dataEncoding, CryptoOutputEncoding outputEncoding, string expected)
	{
		using CryptoStepsHost host = new();

		CryptoHashResultV1 result = await host.Steps.HashV1Async(new(data, DataEncoding: dataEncoding, OutputEncoding: outputEncoding), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.Equal(expected, result.Digest);
	}

	// The limit counts bytes: "é" is two in UTF-8, and four characters of Base64 are three here
	[Theory]
	[InlineData("éé", CryptoDataEncoding.Utf8)]
	[InlineData("AAAAAA==", CryptoDataEncoding.Base64)]
	public async Task Hash_DataAtTheLimit_IsHashed(string data, CryptoDataEncoding encoding)
	{
		using CryptoStepsHost host = new(maxInputBytes: 4);

		CryptoHashResultV1 result = await host.Steps.HashV1Async(new(data, DataEncoding: encoding), CryptoStepsHost.Token).ConfigureAwait(true);

		Assert.NotEmpty(result.Digest);
	}

	[Theory]
	[InlineData("ééa", CryptoDataEncoding.Utf8)]
	[InlineData("AAAAAAA=", CryptoDataEncoding.Base64)]
	[InlineData("not base64!", CryptoDataEncoding.Base64)]
	public async Task Hash_UnusableData_Fails(string data, CryptoDataEncoding encoding)
	{
		using CryptoStepsHost host = new(maxInputBytes: 4);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.HashV1Async(new(data, DataEncoding: encoding), CryptoStepsHost.Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Hash_CancelledToken_Cancels()
	{
		using CryptoStepsHost host = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.HashV1Async(new("abc"), cancelled.Token)).ConfigureAwait(true);
	}
}
