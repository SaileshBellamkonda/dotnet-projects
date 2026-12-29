// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Redpanda;

public sealed class RedpandaContainerTest : IAsyncLifetime
{
	private readonly RedpandaContainer _redpandaContainer = new RedpandaBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _redpandaContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _redpandaContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConsumerReturnsProducerMessage()
	{
		// Given
		const string topic = "sample";

		string bootstrapServer = _redpandaContainer.GetBootstrapAddress();

		var producerConfig = new ProducerConfig
		{
			BootstrapServers = bootstrapServer
		};

		var consumerConfig = new ConsumerConfig
		{
			BootstrapServers = bootstrapServer,
			GroupId = "sample-consumer",
			AutoOffsetReset = AutoOffsetReset.Earliest
		};

		var message = new Message<string, string>
		{
			Value = Guid.NewGuid().ToString("D")
		};

		// When
		using IProducer<string, string> producer = new ProducerBuilder<string, string>(producerConfig).Build();
		_ = await producer.ProduceAsync(topic, message, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(consumerConfig).Build();
		consumer.Subscribe(topic);

		ConsumeResult<string, string> result = consumer.Consume(TimeSpan.FromSeconds(15));

		// Then
		Assert.NotNull(result);
		Assert.Equal(message.Value, result.Message.Value);
		Assert.Equal(_redpandaContainer.GetBootstrapAddress(), _redpandaContainer.GetConnectionString());
	}
}
