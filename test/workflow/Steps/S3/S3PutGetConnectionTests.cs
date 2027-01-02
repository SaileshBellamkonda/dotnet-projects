// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>
/// What a put and a get take from the connection: who may use it, the settings that cannot be used, and the checksum switch for S3 compatible
/// stores that do not accept the checksums the AWS client adds on its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class S3PutGetConnectionTests : IDisposable
{
	private readonly FakeS3Server _store = new();

	public void Dispose() => _store.Dispose();

	[Theory]
	[InlineData("AllowedSteps:0", "Other/Step")]
	[InlineData("Type", "sqs")]
	[InlineData("Auth:SecretAccessKey", null)]
	[InlineData("ForcePathStyle", "yes")]
	[InlineData("ChecksumWhenRequired", "1")]
	[InlineData("ServiceUrl", "ftp://store.example.test")]
	[InlineData("ServiceUrl", "https://user@store.example.test")]
	public async Task PutV1Async_ConnectionThatCannotBeUsed_MakesNoCall(string setting, string? value)
	{
		await using ServiceProvider provider = Services((setting, value));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(Request)).ConfigureAwait(true);

		Assert.Equal(0, _store.Requests);
	}

	// A store reads the first segment of a path as the bucket, or the path as the start of the key, so an object other than the one the allow
	// list was asked about would be read or written.
	[Theory]
	[InlineData("http://127.0.0.1:{0}/other", "true")]
	[InlineData("http://127.0.0.1:{0}/other", "false")]
	[InlineData("http://127.0.0.1:{0}//", "true")]
	[InlineData("http://localhost:{0}/other", "false")]
	public async Task PutV1Async_ServiceUrlWithAPath_MakesNoCall(string address, string forcePathStyle)
	{
		string serviceUrl = string.Format(CultureInfo.InvariantCulture, address, new Uri(_store.Url).Port);
		await using ServiceProvider provider = S3StepsHost.Services(
			S3StepsHost.Connection(_store.Url, ("ServiceUrl", serviceUrl), ("ForcePathStyle", forcePathStyle)),
			static options => options.AllowedDestinations.Add("*"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(Request)).ConfigureAwait(true);

		Assert.Contains("has a path", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, _store.Requests);
	}

	[Fact]
	public async Task PutV1Async_AllowedStepsThatNameTheStep_CallsTheStore()
	{
		_store.Answer = static _ => (HttpStatusCode.OK, string.Empty);
		await using ServiceProvider provider = Services(("AllowedSteps:0", "S3/Put"));

		S3PutResultV1 result = await provider.PutAsync(Request).ConfigureAwait(true);

		Assert.Equal(("data", "a.txt", 1L), (result.Bucket, result.Key, result.Size));
		Assert.Equal(1, _store.Requests);
	}

	// The client announces a checksum of its own with x-amz-sdk-checksum-algorithm.
	[Theory]
	[InlineData("false", true)]
	[InlineData("true", false)]
	public async Task PutV1Async_ChecksumSwitch_DecidesWhetherAChecksumIsSent(string whenRequired, bool sent)
	{
		_store.Answer = static _ => (HttpStatusCode.OK, string.Empty);
		await using ServiceProvider provider = Services(("ChecksumWhenRequired", whenRequired));

		_ = await provider.PutAsync(Request).ConfigureAwait(true);

		Assert.Equal(sent, _store.LastHeaders.Contains("x-amz-sdk-checksum-algorithm", StringComparer.OrdinalIgnoreCase));
	}

	[Fact]
	public async Task GetV1Async_ObjectOverTheInlineLimit_Fails()
	{
		// The limit holds whatever length the store states.
		_store.Answer = static _ => (HttpStatusCode.OK, "123456789");
		await using ServiceProvider provider = S3StepsHost.Services(S3StepsHost.Connection(_store.Url), static options =>
		{
			options.AllowedDestinations.Add("*");
			options.MaxInlineBytes = 8;
		});

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "a.txt"))).ConfigureAwait(true);

		Assert.Contains("MaxInlineBytes", thrown.Message, StringComparison.Ordinal);
	}

	private static S3PutRequestV1 Request => new(S3StepsHost.NAME, "data", "a.txt", Text: "x");

	private ServiceProvider Services((string Key, string? Value) change)
		=> S3StepsHost.Services(S3StepsHost.Connection(_store.Url, change), static options => options.AllowedDestinations.Add("*"));
}
