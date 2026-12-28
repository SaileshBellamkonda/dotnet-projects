// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.PubSub;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public sealed class PubSubContainerTest : IAsyncLifetime
{
	private readonly PubSubContainer _pubSubContainer = new PubSubBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _pubSubContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _pubSubContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task SubTopicReturnsPubMessage()
	{
		// Given
		const string helloPubSub = "Hello, PubSub!";

		const string projectId = "hello-pub-sub";

		const string topicId = "hello-topic";

		const string subscriptionId = "hello-subscription";

		TopicName topicName = new TopicName(projectId, topicId);

		SubscriptionName subscriptionName = new SubscriptionName(projectId, subscriptionId);

		PubsubMessage message = new PubsubMessage();
		message.Data = ByteString.CopyFromUtf8(helloPubSub);

		PublisherServiceApiClientBuilder publisherClientBuilder = new PublisherServiceApiClientBuilder();
		publisherClientBuilder.Endpoint = _pubSubContainer.GetEmulatorEndpoint();
		publisherClientBuilder.ChannelCredentials = ChannelCredentials.Insecure;

		SubscriberServiceApiClientBuilder subscriberClientBuilder = new SubscriberServiceApiClientBuilder();
		subscriberClientBuilder.Endpoint = _pubSubContainer.GetEmulatorEndpoint();
		subscriberClientBuilder.ChannelCredentials = ChannelCredentials.Insecure;

		// When
		PublisherServiceApiClient publisher = await publisherClientBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await publisher.CreateTopicAsync(topicName)
			.ConfigureAwait(true);

		SubscriberServiceApiClient subscriber = await subscriberClientBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await subscriber.CreateSubscriptionAsync(subscriptionName, topicName, null, 60)
			.ConfigureAwait(true);

		_ = await publisher.PublishAsync(topicName, [message])
			.ConfigureAwait(true);

		PullResponse response = await subscriber.PullAsync(subscriptionName, 1)
			.ConfigureAwait(true);

		await subscriber.AcknowledgeAsync(subscriptionName, response.ReceivedMessages.Select(receivedMessage => receivedMessage.AckId))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(helloPubSub, response.ReceivedMessages.Single().Message.Data.ToStringUtf8());
		Assert.Equal(_pubSubContainer.GetEmulatorEndpoint(), _pubSubContainer.GetConnectionString());
	}
}
