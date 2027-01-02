// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>
/// The connection string, and the shared access key inside it, never leave the step, the log or the tester when the client repeats them. A real
/// service cannot be made to repeat a key, so the client seam does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusSendRedactionTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, false)]
	[InlineData(true, true, true)]
	public async Task SendV1Async_SecretRepeatedByTheClient_IsNotInTheFailureOrTheLog(bool atConnect, bool keyOnly, bool fromReference)
	{
		string repeated = keyOnly ? ServiceBusStepsHost.KEY : ServiceBusStepsHost.CONNECTION_STRING;
		InvalidOperationException failure = new($"Unauthorized access with '{repeated}'");
		FakeServiceBus bus = atConnect ? new() { ConnectFailure = failure } : new() { SendFailure = failure };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			bus, static options => options.AllowedDestinations.Add("*"), Settings(fromReference), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(ServiceBusStepsHost.NAME, "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, thrown.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TestAsync_SecretRepeatedByTheClient_IsNotInTheResultOrTheLog(bool fromReference)
	{
		FakeServiceBus bus = new() { ConnectFailure = new InvalidOperationException($"Unauthorized access with '{ServiceBusStepsHost.CONNECTION_STRING}'") };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus, settings: Settings(fromReference), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "servicebus");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(ServiceBusStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, result.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, log.Text, StringComparison.Ordinal);
	}

	private static Dictionary<string, string?> Settings(bool fromReference)
	{
		if (!fromReference)
		{
			return ServiceBusStepsHost.Connection();
		}

		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection("secret:config:Secrets:Bus");
		settings["Secrets:Bus"] = ServiceBusStepsHost.CONNECTION_STRING;
		return settings;
	}
}
