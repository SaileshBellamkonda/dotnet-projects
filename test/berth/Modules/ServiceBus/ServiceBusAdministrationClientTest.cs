// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ServiceBus;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class ServiceBusAdministrationClientTest : IAsyncLifetime
{
	private readonly ServiceBusContainer _serviceBusContainer;

	private ServiceBusAdministrationClientTest(ServiceBusContainer serviceBusContainer)
	{
		_serviceBusContainer = serviceBusContainer;
	}

	public async ValueTask InitializeAsync() => await _serviceBusContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task CreateQueueViaServiceBusAdministrationClient()
	{
		// Given
		const string helloServiceBus = "Hello, Service Bus!";

		string queueName = $"sample-queue-{Guid.NewGuid()}";

		// By default, the emulator uses the following configuration:
		// https://learn.microsoft.com/en-us/azure/service-bus-messaging/test-locally-with-service-bus-emulator?tabs=automated-script#interact-with-the-emulator.

		var message = new ServiceBusMessage(helloServiceBus);

		var client = new ServiceBusClient(_serviceBusContainer.GetConnectionString());
		await using ConfiguredAsyncDisposable clientDisposal = client.ConfigureAwait(true);
		var adminClient = new ServiceBusAdministrationClient(_serviceBusContainer.GetHttpConnectionString());

		ServiceBusSender sender = client.CreateSender(queueName);

		ServiceBusReceiver receiver = client.CreateReceiver(queueName);

		// When
		await adminClient.CreateQueueAsync(new CreateQueueOptions(queueName), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await sender.SendMessageAsync(message, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ServiceBusReceivedMessage receivedMessage = await receiver.ReceiveMessageAsync(cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.NotNull(receivedMessage);
		Assert.Equal(helloServiceBus, receivedMessage.Body.ToString());
	}

	protected virtual ValueTask DisposeAsyncCore() => _serviceBusContainer.DisposeAsync();

	[UsedImplicitly]
	public sealed class ServiceBusDefaultMsSqlConfiguration : ServiceBusAdministrationClientTest
	{
		public ServiceBusDefaultMsSqlConfiguration()
			: base(new ServiceBusBuilder(TestSession.GetImageFromDockerfile())
				.WithAcceptLicenseAgreement(true)
				.Build())
		{
		}
	}
}
