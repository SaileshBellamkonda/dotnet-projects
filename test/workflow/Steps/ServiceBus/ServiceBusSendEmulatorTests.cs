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

	[Theory]
	[InlineData(0)]
	[InlineData(5)]
	public async Task SendV1Async_AcceptedMessage_Arrives(int delaySeconds)
	{
		string connectionString = emulator.RequireConnectionString();
		using ServiceProvider provider = ServiceBusStepsHost.Services(
			null, static options => options.AllowedDestinations.Add("queue.1"), ServiceBusStepsHost.Connection(connectionString));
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
}
