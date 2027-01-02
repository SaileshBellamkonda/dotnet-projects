// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Azure.Core;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>What a put and a get take from the connection: who may use it, the settings that cannot be used and the host credential.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobPutGetConnectionTests : IDisposable
{
	private readonly FakeBlobServer _account = new();

	public void Dispose() => _account.Dispose();

	[Theory]
	[InlineData("AllowedSteps:0", "Other/Step")]
	[InlineData("Type", "s3")]
	[InlineData("ConnectionString", null)]
	[InlineData("ConnectionString", "not a connection string")]
	// Both ways to reach the account at once.
	[InlineData("AccountUrl", "https://devaccount.example.test")]
	// With a host name the client would take the account in the path for the container and write outside what the allow list admits.
	[InlineData("ConnectionString", "AccountName=devaccount;AccountKey=enE5;BlobEndpoint=https://localhost:1/devaccount;")]
	public async Task PutV1Async_ConnectionThatCannotBeUsed_MakesNoCall(string setting, string? value)
	{
		await using ServiceProvider provider = Services(null, (setting, value));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(Request)).ConfigureAwait(true);

		Assert.Equal(0, _account.Requests);
	}

	// Only an IP address has its account in the path, as one segment. Any other path moves the container or the blob to another one than the
	// allow list was asked about.
	[Theory]
	[InlineData("http://127.0.0.1:{0}")]
	[InlineData("http://127.0.0.1:{0}/devaccount/extra")]
	[InlineData("http://127.0.0.1:{0}//devaccount")]
	[InlineData("http://localhost:{0}//")]
	public async Task PutV1Async_AddressWithAPathThatMovesTheBlob_MakesNoCall(string address)
	{
		string endpoint = string.Format(CultureInfo.InvariantCulture, address, new Uri(_account.Url).Port);
		await using ServiceProvider provider = Services(
			null, ("ConnectionString", $"AccountName=devaccount;AccountKey=enE5;BlobEndpoint={endpoint};"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(Request)).ConfigureAwait(true);

		Assert.Contains("path of the address", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, _account.Requests);
	}

	// A token never crosses the network in the clear, and an account URL needs a credential under the name of the connection.
	[Theory]
	[InlineData("http://devaccount.example.test", true)]
	[InlineData("https://devaccount.example.test?sv=1", true)]
	[InlineData("https://devaccount.example.test", false)]
	public async Task PutV1Async_AccountUrlThatCannotBeUsed_NeverAsksForAToken(string address, bool registered)
	{
		RecordingCredential credential = new();
		await using ServiceProvider provider = Services(registered ? credential : null, ("ConnectionString", null), ("AccountUrl", address));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(Request)).ConfigureAwait(true);

		Assert.Equal(0, credential.Asked);
	}

	[Fact]
	public async Task GetV1Async_AccountUrl_SignsInWithTheCredentialOfTheConnection()
	{
		RecordingCredential credential = new();
		// The fake account speaks no TLS, so the call fails once the token is asked for.
		string address = $"https://127.0.0.1:{new Uri(_account.Url).Port}/devaccount";
		await using ServiceProvider provider = Services(credential, ("ConnectionString", null), ("AccountUrl", address));

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "a.txt"))).ConfigureAwait(true);

		Assert.True(credential.Asked > 0);
	}

	[Fact]
	public async Task PutV1Async_AllowedStepsThatNameTheStep_CallsTheAccount()
	{
		_account.Answer = static _ => (HttpStatusCode.Created, string.Empty);
		await using ServiceProvider provider = Services(null, ("AllowedSteps:0", "AzureBlob/Put"));

		AzureBlobPutResultV1 result = await provider.PutAsync(Request).ConfigureAwait(true);

		Assert.Equal(("data", "a.txt", 1L), (result.Container, result.Key, result.Size));
		Assert.Equal(1, _account.Requests);
	}

	[Fact]
	public async Task GetV1Async_BlobOverTheInlineLimit_Fails()
	{
		_account.Answer = static _ => (HttpStatusCode.OK, "123456789");
		await using ServiceProvider provider = AzureBlobStepsHost.Services(AzureBlobStepsHost.Connection(_account.Url), static options =>
		{
			options.AllowedDestinations.Add("*");
			options.MaxInlineBytes = 8;
		});

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "a.txt"))).ConfigureAwait(true);

		Assert.Contains("MaxInlineBytes", thrown.Message, StringComparison.Ordinal);
	}

	private static AzureBlobPutRequestV1 Request => new(AzureBlobStepsHost.NAME, "data", "a.txt", Text: "x");

	private ServiceProvider Services(TokenCredential? credential, params (string Key, string? Value)[] changes)
		=> AzureBlobStepsHost.Services(
			AzureBlobStepsHost.Connection(_account.Url, changes),
			static options => options.AllowedDestinations.Add("*"),
			credential: credential);

	private sealed class RecordingCredential : TokenCredential
	{
		public int Asked { get; private set; }

		public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
		{
			Asked++;
			return new AccessToken("zq9-token", DateTimeOffset.UtcNow.AddHours(1));
		}

		public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
			=> ValueTask.FromResult(GetToken(requestContext, cancellationToken));
	}
}
