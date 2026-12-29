// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.EventHubs;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class EventHubsContainerTest : IAsyncLifetime
{
	private const string EVENT_HUBS_NAME = "eh-1";

	private const string EVENT_HUBS_CONSUMER_GROUP_NAME = "cg-1";

	private readonly EventHubsContainer _eventHubsContainer;

	private EventHubsContainerTest(EventHubsContainer eventHubsContainer)
	{
		_eventHubsContainer = eventHubsContainer;
	}

	// # --8<-- [start:UseEventHubsContainer]
	public async ValueTask InitializeAsync() => await _eventHubsContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	private static EventHubsServiceConfiguration GetServiceConfiguration() => EventHubsServiceConfiguration.Create().WithEntity(EVENT_HUBS_NAME, 2, EventHubConsumerClient.DefaultConsumerGroupName, EVENT_HUBS_CONSUMER_GROUP_NAME);

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task SendEventDataBatchShouldNotThrowException()
	{
		// Given
		string message = Guid.NewGuid().ToString("D");

		var readOptions = new ReadEventOptions
		{
			MaximumWaitTime = TimeSpan.FromSeconds(5)
		};

		var producer = new EventHubProducerClient(_eventHubsContainer.GetConnectionString(), EVENT_HUBS_NAME);
		await using ConfiguredAsyncDisposable producerDisposal = producer.ConfigureAwait(true);

		var consumer = new EventHubConsumerClient(EVENT_HUBS_CONSUMER_GROUP_NAME, _eventHubsContainer.GetConnectionString(), EVENT_HUBS_NAME);
		await using ConfiguredAsyncDisposable consumerDisposal = consumer.ConfigureAwait(true);

		// When
		using EventDataBatch eventDataBatch = await producer.CreateBatchAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = eventDataBatch.TryAdd(new EventData(message));

		await producer.SendAsync(eventDataBatch, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using ConfiguredCancelableAsyncEnumerable<PartitionEvent>.Enumerator asyncEnumerator = consumer.ReadEventsAsync(readOptions, TestContext.Current.CancellationToken)
			.WithCancellation(TestContext.Current.CancellationToken)
			.GetAsyncEnumerator();

		_ = await asyncEnumerator.MoveNextAsync();

		// Then
		Assert.Equal(message, Encoding.Default.GetString(asyncEnumerator.Current.Data.Body.Span));
		Assert.Equal(_eventHubsContainer.GetConnectionString(), _eventHubsContainer.GetConnectionString(ConnectionMode.Host));
	}
	// # --8<-- [end:UseEventHubsContainer]

	protected virtual ValueTask DisposeAsyncCore() => _eventHubsContainer.DisposeAsync();

	// # --8<-- [start:CreateEventHubsContainer]
	[UsedImplicitly]
	public sealed class EventHubsDefaultAzuriteConfiguration : EventHubsContainerTest
	{
		public EventHubsDefaultAzuriteConfiguration()
			: base(new EventHubsBuilder(TestSession.GetImageFromDockerfile())
				.WithAcceptLicenseAgreement(true)
				.WithConfigurationBuilder(GetServiceConfiguration())
				.Build())
		{
		}
	}
	// # --8<-- [end:CreateEventHubsContainer]

	[UsedImplicitly]
	public sealed class EventHubsCustomAzuriteConfiguration(EventHubsContainerTest.DatabaseFixture fixture) : EventHubsContainerTest(new EventHubsBuilder(TestSession.GetImageFromDockerfile())
				.WithAcceptLicenseAgreement(true)
				.WithConfigurationBuilder(GetServiceConfiguration())
				// # --8<-- [start:ReuseExistingAzuriteContainer]
				.WithAzuriteContainer((fixture ?? throw new ArgumentNullException(nameof(fixture))).Network, fixture.Container, DatabaseFixture.AzuriteNetworkAlias)
				// # --8<-- [end:ReuseExistingAzuriteContainer]
				.Build()), IClassFixture<DatabaseFixture>
	{
	}

	[UsedImplicitly]
	public sealed class DatabaseFixture
	{
		public DatabaseFixture()
		{
			Network = new NetworkBuilder()
				.Build();

			Container = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.28.0@sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375")
				.WithNetwork(Network)
				.WithNetworkAliases(AzuriteNetworkAlias)
				.Build();
		}

		public static string AzuriteNetworkAlias => EventHubsBuilder.AZURITE_NETWORK_ALIAS;

		public INetwork Network { get; }

		public AzuriteContainer Container { get; }
	}
}
