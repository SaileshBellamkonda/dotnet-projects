// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>What a failed produce and the connection tester say, by the code that the client or the cluster gives.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaProduceFailureTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static readonly KafkaProduceRequestV1 _request = new(KafkaStepsHost.NAME, "orders", "{}", "id-1");

	[Theory]
	[InlineData(ErrorCode.Local_MsgTimedOut, "did not answer in time")]
	[InlineData(ErrorCode.Local_Transport, "could not be reached")]
	[InlineData(ErrorCode.TopicAuthorizationFailed, "refused the access")]
	[InlineData(ErrorCode.MsgSizeTooLarge, "MsgSizeTooLarge")]
	public async Task ProduceV1Async_RefusedByTheClient_FailsSayingWhy(ErrorCode code, string expected)
	{
		FakeKafka kafka = new() { ProduceFailure = new KafkaException(new Error(code, "reason of the cluster")) };
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(_request)).ConfigureAwait(true);

		Assert.Contains(KafkaStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	// Nothing listens on the port, so this uses the client library and needs no broker
	[Fact]
	public async Task ProduceV1Async_ToAnUnreachableBroker_FailsNamingTheConnection()
	{
		await using ServiceProvider provider = KafkaStepsHost.Services(
			null,
			static options =>
			{
				options.AllowedDestinations.Add("*");
				options.AllowPlaintext = true;
			},
			KafkaStepsHost.Plaintext(ClosedAddress()));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(_request)).ConfigureAwait(true);

		Assert.Contains(KafkaStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains("could not be reached", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ProduceConnectionTester_ToAnUnreachableBroker_SaysUnreachable()
	{
		await using ServiceProvider provider = KafkaStepsHost.Services(
			null, static options => options.AllowPlaintext = true, KafkaStepsHost.Plaintext(ClosedAddress()));

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.Unreachable, result.Reason);
	}

	[Theory]
	[InlineData(null, ConnectionFailureReason.None)]
	[InlineData(ErrorCode.Local_Authentication, ConnectionFailureReason.Unauthorized)]
	[InlineData(ErrorCode.Local_Resolve, ConnectionFailureReason.Unreachable)]
	[InlineData(ErrorCode.Local_TimedOut, ConnectionFailureReason.Timeout)]
	[InlineData(ErrorCode.UnsupportedVersion, ConnectionFailureReason.Rejected)]
	public async Task ProduceConnectionTester_SaysWhetherTheClusterAnswers(ErrorCode? code, ConnectionFailureReason expected)
	{
		FakeKafka kafka = new() { ProbeFailure = code is { } failed ? new KafkaException(new Error(failed)) : null };
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka);

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.Equal((expected == ConnectionFailureReason.None, expected), (result.Succeeded, result.Reason));
		Assert.Empty(kafka.Produced);
	}

	// The connection guard: a connection that names other steps does not admit this one
	[Fact]
	public async Task ProduceV1Async_StepTheConnectionDoesNotAdmit_FailsBeforeAnyConnection()
	{
		Dictionary<string, string?> settings = KafkaStepsHost.Connection();
		settings[$"Connections:{KafkaStepsHost.NAME}:AllowedSteps:0"] = "Http/";
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"), settings);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(_request)).ConfigureAwait(true);

		Assert.Empty(kafka.Connections);
	}

	[Fact]
	public async Task ProduceV1Async_Twice_OpensTheLinkOnceUntilItIsLostOrTheSettingsChange()
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"));

		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);
		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);
		_ = Assert.Single(kafka.Connections);

		kafka.LinksOpen = false;
		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);
		Assert.Equal(2, kafka.Connections.Count);

		kafka.LinksOpen = true;
		provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()[$"Connections:{KafkaStepsHost.NAME}:Password"] = "rotated";
		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);
		Assert.Equal("rotated", kafka.Connections[^1].Password);
		Assert.Equal(3, kafka.Connections.Count);
	}

	// Another send may still be on the replaced link, so it closes only with the connector.
	[Fact]
	public async Task ProduceV1Async_AfterTheSettingsChanged_ClosesTheOldLinkOnlyWithTheConnector()
	{
		FakeKafka kafka = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, static options => options.AllowedDestinations.Add("*"));
		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);

		provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()[$"Connections:{KafkaStepsHost.NAME}:Password"] = "rotated";
		_ = await provider.ProduceAsync(_request).ConfigureAwait(true);

		Assert.Equal(2, kafka.Connections.Count);
		Assert.Equal(0, kafka.DisposedLinks);
		await provider.DisposeAsync().ConfigureAwait(true);
		Assert.Equal(2, kafka.DisposedLinks);
	}

	private static async Task<ConnectionTestResult> TestAsync(ServiceProvider provider)
	{
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "kafka");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(KafkaStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");
		return await tester.TestAsync(connection, Token).ConfigureAwait(true);
	}

	// A port the system just gave out and took back
	private static string ClosedAddress()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
	}
}
