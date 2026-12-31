// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>The send step against the Service Bus emulator: what arrives is what the request says.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusSendEmulatorTests(ServiceBusEmulatorFixture emulator) : IClassFixture<ServiceBusEmulatorFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The emulator speaks AMQP without TLS, which the host has to allow.
	private static void Allow(ServiceBusStepOptions options, string destination)
	{
		options.AllowedDestinations.Add(destination);
		options.AllowPlaintext = true;
	}

	[Theory]
	[InlineData(0)]
	[InlineData(5)]
	public async Task SendV1Async_AcceptedMessage_Arrives(int delaySeconds)
	{
		string connectionString = emulator.RequireConnectionString();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			null, static options => Allow(options, "queue.1"), ServiceBusStepsHost.Connection(connectionString));
		DateTimeOffset? scheduled = delaySeconds == 0 ? null : DateTimeOffset.UtcNow.AddSeconds(delaySeconds);
		string messageId = Guid.NewGuid().ToString("N");

		_ = await provider.SendAsync(new ServiceBusSendRequestV1(
			ServiceBusStepsHost.NAME, "queue.1", "{\"id\":1}", messageId, "application/json", "created",
			Properties: new Dictionary<string, string> { ["tenant"] = "a" }, ScheduledTime: scheduled)).ConfigureAwait(true);

		ServiceBusClient client = new(connectionString);
		await using ConfiguredAsyncDisposable clientDisposal = client.ConfigureAwait(true);
		ServiceBusReceiver receiver = client.CreateReceiver("queue.1", new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.ReceiveAndDelete });
		ServiceBusReceivedMessage? received = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(60), Token).ConfigureAwait(true);

		Assert.NotNull(received);
		Assert.Equal(
			(messageId, "{\"id\":1}", "application/json", "created", "a"),
			(received.MessageId, received.Body.ToString(), received.ContentType, received.Subject, (string)received.ApplicationProperties["tenant"]));
	}

	[Fact]
	public async Task SendV1Async_ToAQueueThatDoesNotExist_Fails()
	{
		string connectionString = emulator.RequireConnectionString();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			null, static options => Allow(options, "*"), ServiceBusStepsHost.Connection(connectionString));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(ServiceBusStepsHost.NAME, "no-such-queue", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains("MessagingEntityNotFound", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendConnectionTester_AgainstTheEmulator_Succeeds()
	{
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			null, static options => Allow(options, "*"), ServiceBusStepsHost.Connection(emulator.RequireConnectionString()));
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "servicebus");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(ServiceBusStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal((true, ConnectionFailureReason.None), (result.Succeeded, result.Reason));
	}
}
