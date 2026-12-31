// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>
/// A secret of the connection that the broker or the client repeats never leaves the step, the log or the tester. A real broker cannot be made
/// to repeat a password, so the client seam does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqPublishRedactionTests
{
	private const string REFERENCED = "zq9-referenced-secret";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task PublishV1Async_SecretRepeatedByTheBroker_IsNotInTheFailureOrTheLog(bool atConnect, bool fromReference)
	{
		string secret = fromReference ? REFERENCED : RabbitMqStepsHost.PASSWORD;
		InvalidOperationException failure = new($"ACCESS_REFUSED for password '{secret}'");
		FakeRabbitMqBroker broker = atConnect ? new() { ConnectFailure = failure } : new() { PublishFailure = failure };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = RabbitMqStepsHost.Services(
			broker, static options => options.AllowedDestinations.Add("*"), Settings(fromReference), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => provider.PublishAsync(new RabbitMqPublishRequestV1(RabbitMqStepsHost.NAME, "", "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(RabbitMqStepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(secret, thrown.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		Assert.DoesNotContain(secret, log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TestAsync_SecretRepeatedByTheClient_IsNotInTheResultOrTheLog()
	{
		FakeRabbitMqBroker broker = new() { ConnectFailure = new InvalidOperationException($"ACCESS_REFUSED for password '{REFERENCED}'") };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = RabbitMqStepsHost.Services(broker, settings: Settings(fromReference: true), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "rabbitmq");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(RabbitMqStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		Assert.DoesNotContain(REFERENCED, result.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(REFERENCED, log.Text, StringComparison.Ordinal);
	}

	private static Dictionary<string, string?> Settings(bool fromReference)
	{
		if (!fromReference)
		{
			return RabbitMqStepsHost.Connection();
		}

		Dictionary<string, string?> settings = RabbitMqStepsHost.Connection(("Auth:Password", "secret:config:Secrets:Rabbit"));
		settings["Secrets:Rabbit"] = REFERENCED;
		return settings;
	}
}
