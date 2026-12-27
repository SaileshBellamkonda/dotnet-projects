// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Redpanda;

public sealed class RedpandaContainerTest : IAsyncLifetime
{
	private readonly RedpandaContainer _redpandaContainer = new RedpandaBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _redpandaContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _redpandaContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConsumerReturnsProducerMessage()
	{
		// Given
		const string topic = "sample";

		var bootstrapServer = _redpandaContainer.GetBootstrapAddress();

		var producerConfig = new ProducerConfig();
		producerConfig.BootstrapServers = bootstrapServer;

		var consumerConfig = new ConsumerConfig();
		consumerConfig.BootstrapServers = bootstrapServer;
		consumerConfig.GroupId = "sample-consumer";
		consumerConfig.AutoOffsetReset = AutoOffsetReset.Earliest;

		var message = new Message<string, string>();
		message.Value = Guid.NewGuid().ToString("D");

		// When
		using var producer = new ProducerBuilder<string, string>(producerConfig).Build();
		_ = await producer.ProduceAsync(topic, message, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using var consumer = new ConsumerBuilder<string, string>(consumerConfig).Build();
		consumer.Subscribe(topic);

		var result = consumer.Consume(TimeSpan.FromSeconds(15));

		// Then
		Assert.NotNull(result);
		Assert.Equal(message.Value, result.Message.Value);
		Assert.Equal(_redpandaContainer.GetBootstrapAddress(), _redpandaContainer.GetConnectionString());
	}
}
