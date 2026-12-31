// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Sqs.Internal;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>What a send and the tester read from a connection.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsSendConnectionTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SendV1Async_ConnectionWithKeys_OpensWithThemAndReturnsTheServiceId()
	{
		FakeSqs sqs = new() { ServiceMessageId = "service-7" };
		await using ServiceProvider provider = Services(sqs, SqsStepsHost.Connection());

		SqsSendResultV1 result = await provider.SendAsync(Request()).ConfigureAwait(true);

		Assert.Equal(("orders", "id-1", "service-7"), (result.Queue, result.MessageId, result.ServiceMessageId));
		SqsConnectionSettings opened = Assert.Single(sqs.Connections);
		Assert.Equal(("eu-west-1", SqsStepsHost.ACCESS_KEY, SqsStepsHost.SECRET_KEY), (opened.Region, opened.AccessKeyId, opened.SecretAccessKey));
		Assert.Single(sqs.Sent);
	}

	[Fact]
	public async Task SendV1Async_ConnectionWithoutKeys_LeavesTheCredentialsToTheSdk()
	{
		FakeSqs sqs = new();
		await using ServiceProvider provider = Services(sqs, Without("Auth:AccessKeyId", "Auth:SecretAccessKey"));

		_ = await provider.SendAsync(Request()).ConfigureAwait(true);

		SqsConnectionSettings opened = Assert.Single(sqs.Connections);
		Assert.Null(opened.AccessKeyId);
		Assert.Null(opened.SecretAccessKey);
	}

	// One half of a key is a mistake, and the default credentials would hide it
	[Theory]
	[InlineData("Auth:AccessKeyId")]
	[InlineData("Auth:SecretAccessKey")]
	public async Task SendV1Async_OnlyOneKey_Fails(string missing)
		=> await AssertRefusedAsync(Without(missing), missing).ConfigureAwait(true);

	[Fact]
	public async Task SendV1Async_NeitherRegionNorServiceUrl_Fails()
		=> await AssertRefusedAsync(Without("Region"), "Region").ConfigureAwait(true);

	[Theory]
	[InlineData("ftp://sqs.example.test", "ServiceUrl")]
	[InlineData("https://user@sqs.example.test", "ServiceUrl")]
	[InlineData("https://sqs.example.test/queues", "ServiceUrl")]
	[InlineData("http://sqs.example.test:9324", "AllowPlaintext")]
	public async Task SendV1Async_UnusableServiceUrl_Fails(string address, string named)
		=> await AssertRefusedAsync(SqsStepsHost.At(address), named).ConfigureAwait(true);

	[Fact]
	public async Task SendV1Async_ConnectionOfAnotherType_Fails()
	{
		Dictionary<string, string?> settings = SqsStepsHost.Connection();
		settings[$"Connections:{SqsStepsHost.NAME}:Type"] = "s3";

		await AssertRefusedAsync(settings, "sqs").ConfigureAwait(true);
	}

	[Fact]
	public async Task SendV1Async_ConnectionForOtherSteps_Fails()
	{
		Dictionary<string, string?> settings = SqsStepsHost.Connection();
		settings[$"Connections:{SqsStepsHost.NAME}:AllowedSteps:0"] = "Kafka/";

		await AssertRefusedAsync(settings, SqsStepsHost.NAME).ConfigureAwait(true);
	}

	[Fact]
	public async Task TestAsync_ServiceAnswers_SucceedsWithoutSending()
	{
		FakeSqs sqs = new();
		await using ServiceProvider provider = Services(sqs, SqsStepsHost.Connection());

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(1, sqs.Probes);
		Assert.Empty(sqs.Sent);
	}

	[Fact]
	public async Task TestAsync_ServiceDoesNotAnswer_ReportsAReason()
	{
		FakeSqs sqs = new() { ProbeFailure = new HttpRequestException(HttpRequestError.ConnectionError) };
		await using ServiceProvider provider = Services(sqs, SqsStepsHost.Connection());

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.Unreachable, result.Reason);
	}

	private static SqsSendRequestV1 Request() => new(SqsStepsHost.NAME, "orders", "{}", "id-1");

	private static ServiceProvider Services(FakeSqs sqs, Dictionary<string, string?> settings)
		=> SqsStepsHost.Services(sqs, static options => options.AllowedDestinations.Add("orders"), settings);

	private static Dictionary<string, string?> Without(params string[] keys)
	{
		Dictionary<string, string?> settings = SqsStepsHost.Connection();
		foreach (string key in keys)
		{
			_ = settings.Remove($"Connections:{SqsStepsHost.NAME}:{key}");
		}

		return settings;
	}

	private static async Task AssertRefusedAsync(Dictionary<string, string?> settings, string named)
	{
		FakeSqs sqs = new();
		ServiceProvider provider = Services(sqs, settings);
		await using ConfiguredAsyncDisposable lifetime = provider.ConfigureAwait(true);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(Request())).ConfigureAwait(true);

		Assert.Contains(named, failure.Message, StringComparison.Ordinal);
		Assert.Empty(sqs.Connections);
	}

	private static async Task<ConnectionTestResult> TestAsync(ServiceProvider provider)
	{
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "sqs");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(SqsStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		return await tester.TestAsync(connection, Token).ConfigureAwait(true);
	}
}
