// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>
/// The password never leaves the step, the log or the tester when the client repeats it. A real cluster cannot be made to repeat a password, so the
/// client seam does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaProduceRedactionTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ProduceV1Async_SecretRepeatedByTheClient_IsNotInTheFailureOrTheLog(bool atConnect, bool fromReference)
	{
		InvalidOperationException failure = new($"Authentication failed for '{KafkaStepsHost.PASSWORD}'");
		FakeKafka kafka = atConnect ? new() { ConnectFailure = failure } : new() { ProduceFailure = failure };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(
			kafka, static options => options.AllowedDestinations.Add("*"), Settings(fromReference), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(new KafkaProduceRequestV1(KafkaStepsHost.NAME, "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(KafkaStepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, thrown.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TestAsync_SecretRepeatedByTheClient_IsNotInTheResultOrTheLog(bool fromReference)
	{
		FakeKafka kafka = new() { ConnectFailure = new InvalidOperationException($"Authentication failed for '{KafkaStepsHost.PASSWORD}'") };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = KafkaStepsHost.Services(kafka, settings: Settings(fromReference), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "kafka");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(KafkaStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, result.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, log.Text, StringComparison.Ordinal);
	}

	private static Dictionary<string, string?> Settings(bool fromReference)
	{
		if (!fromReference)
		{
			return KafkaStepsHost.Connection();
		}

		Dictionary<string, string?> settings = KafkaStepsHost.Connection("secret:config:Secrets:Kafka");
		settings["Secrets:Kafka"] = KafkaStepsHost.PASSWORD;
		return settings;
	}
}
