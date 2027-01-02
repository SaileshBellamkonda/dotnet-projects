// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

using GoldBull.Workflow.Steps.AzureBlob.Internal;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>
/// The links the step signs with the account key, those a delegated key signs, which only the builder can show without an account, and the
/// listings of a fake account.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobSignedLinkTests
{
	private const string NAME = AzureBlobStepsHost.NAME;

	// sp is the permissions of a signature, spr its protocols and se its expiry.
	[Theory]
	[InlineData("https://devaccount.example.test", null, 900, "https", "/data/in/a.txt")]
	[InlineData("http://127.0.0.1:10000/devaccount", 60, 60, "https,http", "/devaccount/data/in/a.txt")]
	public async Task SignedLinkV1Async_AccountKey_SignsAReadLinkThatIsNotLogged(string endpoint, int? requested, int expected, string protocols, string path)
	{
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = AzureBlobStepsHost.Services(
			Endpoint(endpoint), static options => options.AllowedDestinations.Add("data/*"), log);
		DateTimeOffset before = DateTimeOffset.UtcNow;

		AzureBlobSignedLinkResultV1 result = await provider.SignedLinkAsync(
			new AzureBlobSignedLinkRequestV1(NAME, "data", "in/a.txt", LifetimeSeconds: requested)).ConfigureAwait(true);

		Assert.Equal(new Uri(endpoint).Scheme, result.Url.Scheme);
		Assert.Equal(path, result.Url.AbsolutePath);
		Dictionary<string, string> query = Query(result.Url);
		Assert.Equal(("r", protocols, "b"), (query["sp"], query["spr"], query["sr"]));
		Assert.Equal(result.ExpiresAt, DateTimeOffset.Parse(query["se"], CultureInfo.InvariantCulture));
		Assert.InRange(result.ExpiresAt, before.AddSeconds(expected - 1), DateTimeOffset.UtcNow.AddSeconds(expected));
		Assert.DoesNotContain("sig=", log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SignedLinkV1Async_ConnectionStringWithoutAKey_Fails()
	{
		await using ServiceProvider provider = AzureBlobStepsHost.Services(
			AzureBlobStepsHost.Connection(
				"https://devaccount.example.test",
				("ConnectionString", "BlobEndpoint=https://devaccount.example.test;SharedAccessSignature=sv=2024-01-01&sig=zq9sig")),
			static options => options.AllowedDestinations.Add("data/*"));

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.SignedLinkAsync(new AzureBlobSignedLinkRequestV1(NAME, "data", "a.txt"))).ConfigureAwait(true);

		Assert.Contains("account key", thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9sig", thrown.Message, StringComparison.Ordinal);
	}

	// skoid and sktid name who the key was delegated to, which a shared key signature has not.
	[Theory]
	[InlineData(false, "r")]
	[InlineData(true, "cw")]
	public void Signed_DelegatedKey_SignsWhatTheBuilderAllows(bool write, string permissions)
	{
		BlobClient blob = new BlobServiceClient(new Uri("https://devaccount.example.test")).GetBlobContainerClient("data").GetBlobClient("in/a.txt");
		DateTimeOffset expires = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);
		UserDelegationKey key = BlobsModelFactory.UserDelegationKey(
			"object-id", "tenant-id", expires.AddHours(-1), expires, "b", "2025-01-05", AzureBlobStepsHost.ACCOUNT_KEY);
		BlobSasBuilder link = AzureBlobSteps.LinkBuilder(blob.Uri, "data", "in/a.txt", write, expires);

		Uri signed = AzureBlobSteps.Signed(blob.Uri, link.ToSasQueryParameters(key, AzureBlobStepsHost.ACCOUNT));
		Dictionary<string, string> query = Query(signed);

		Assert.Equal("/data/in/a.txt", signed.AbsolutePath);

		Assert.Equal((permissions, "https", "object-id", "tenant-id"), (query["sp"], query["spr"], query["skoid"], query["sktid"]));
		Assert.Equal("2030-01-02T03:04:05Z", query["se"]);
		Assert.NotEmpty(query["sig"]);
	}

	[Fact]
	public async Task ListV1Async_AccountThatNamesNoBlob_ReturnsAnEmptyList()
	{
		using FakeBlobServer account = new()
		{
			Answer = static _ => (HttpStatusCode.OK, "<EnumerationResults><Blobs /><NextMarker /></EnumerationResults>"),
		};
		await using ServiceProvider provider = AzureBlobStepsHost.Services(
			AzureBlobStepsHost.Connection(account.Url), static options => options.AllowedDestinations.Add("*"));

		AzureBlobListResultV1 result = await provider.ListAsync(new AzureBlobListRequestV1(NAME, "data")).ConfigureAwait(true);

		Assert.Empty(result.Entries);
		Assert.Equal((false, null), (result.Truncated, result.ContinuationToken));
	}

	// A real account is named by its host, an emulator by the path below an IP address.
	private static Dictionary<string, string?> Endpoint(string endpoint)
		=> AzureBlobStepsHost.Connection(
			endpoint,
			("ConnectionString", $"AccountName={AzureBlobStepsHost.ACCOUNT};AccountKey={AzureBlobStepsHost.ACCOUNT_KEY};BlobEndpoint={endpoint};"));

	private static Dictionary<string, string> Query(Uri address)
		=> address.Query.TrimStart('?').Split('&').Select(static part => part.Split('=', 2))
			.ToDictionary(static part => part[0], static part => Uri.UnescapeDataString(part[1]), StringComparer.Ordinal);
}
