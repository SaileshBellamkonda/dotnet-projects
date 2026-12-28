// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Kafka;

public sealed class KafkaContainerNetworkTest : IAsyncLifetime
{
	private const string Message = "Message produced by kafkacat";

	private const string Listener = "kafka:19092";

	private const string DataFilePath = "/data/msgs.txt";

	private readonly INetwork _network;

	private readonly KafkaContainer _kafkaContainer;

	private readonly IContainer _kCatContainer;

	public KafkaContainerNetworkTest()
	{
		_network = new NetworkBuilder()
			.Build();

		_kafkaContainer = new KafkaBuilder("confluentinc/cp-kafka:6.1.9")
			.WithNetwork(_network)
			.WithListener(Listener)
			.Build();

		_kCatContainer = new ContainerBuilder("confluentinc/cp-kafkacat:6.1.9")
			.WithNetwork(_network)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithResourceMapping(Encoding.Default.GetBytes(Message), FilePath.Of(DataFilePath))
			.Build();
	}

	public async ValueTask InitializeAsync()
	{
		await _kafkaContainer.StartAsync()
			.ConfigureAwait(false);

		await _kCatContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await _kafkaContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _kCatContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _network.DisposeAsync()
			.ConfigureAwait(false);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConsumesProducedKafkaMessage()
	{
		_ = await _kCatContainer.ExecAsync(new[] { "kafkacat", "-b", Listener, "-t", "msgs", "-P", "-l", DataFilePath }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var execResult = await _kCatContainer.ExecAsync(new[] { "kafkacat", "-b", Listener, "-C", "-t", "msgs", "-c", "1" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(Message, execResult.Stdout.Trim());
	}
}
