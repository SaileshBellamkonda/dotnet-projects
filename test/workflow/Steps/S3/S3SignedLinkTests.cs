// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>
/// The links the step signs without calling the store, and the listing rule of the allow list: a list shows every key with the prefix, so only
/// an entry that ends in <c>*</c> can allow it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class S3SignedLinkTests
{
	private const string NAME = S3StepsHost.NAME;

	// X-Amz-Expires is the lifetime of a signature in seconds; the client rounds it down.
	[Theory]
	[InlineData("https://store.example.test", null, 900)]
	[InlineData("http://store.example.test", 60, 60)]
	public async Task SignedLinkV1Async_Link_HasTheSchemeAndTheLifetimeAndIsNotLogged(string address, int? requested, int expected)
	{
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = S3StepsHost.Services(
			S3StepsHost.Connection(address), static options => options.AllowedDestinations.Add("data/*"), log);
		DateTimeOffset before = DateTimeOffset.UtcNow;

		S3SignedLinkResultV1 result = await provider.SignedLinkAsync(
			new S3SignedLinkRequestV1(NAME, "data", "in/a.txt", LifetimeSeconds: requested)).ConfigureAwait(true);

		Assert.Equal(new Uri(address).Scheme, result.Url.Scheme);
		Assert.Equal("/data/in/a.txt", result.Url.AbsolutePath);
		string expires = result.Url.Query.TrimStart('?').Split('&').Single(static part => part.StartsWith("X-Amz-Expires=", StringComparison.Ordinal));
		Assert.InRange(int.Parse(expires.AsSpan(expires.IndexOf('=', StringComparison.Ordinal) + 1), CultureInfo.InvariantCulture), expected - 1, expected);
		Assert.InRange(result.ExpiresAt, before.AddSeconds(expected), DateTimeOffset.UtcNow.AddSeconds(expected));
		Assert.DoesNotContain("X-Amz-Signature", log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ListV1Async_PrefixAllowedByAnExactEntryOnly_MakesNoCall()
	{
		using FakeS3Server store = new();
		await using ServiceProvider provider = S3StepsHost.Services(
			S3StepsHost.Connection(store.Url), static options => options.AllowedDestinations.Add("data/in/a.txt"));

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.ListAsync(new S3ListRequestV1(NAME, "data", "in/a.txt"))).ConfigureAwait(true);

		Assert.Equal(0, store.Requests);
	}

	[Fact]
	public async Task ListV1Async_StoreThatNamesNoObject_ReturnsAnEmptyList()
	{
		using FakeS3Server store = new()
		{
			Answer = static _ => (HttpStatusCode.OK, "<ListBucketResult><IsTruncated>false</IsTruncated></ListBucketResult>"),
		};
		await using ServiceProvider provider = S3StepsHost.Services(
			S3StepsHost.Connection(store.Url), static options => options.AllowedDestinations.Add("*"));

		S3ListResultV1 result = await provider.ListAsync(new S3ListRequestV1(NAME, "data")).ConfigureAwait(true);

		Assert.Empty(result.Entries);
		Assert.Equal((false, null), (result.Truncated, result.ContinuationToken));
	}
}
