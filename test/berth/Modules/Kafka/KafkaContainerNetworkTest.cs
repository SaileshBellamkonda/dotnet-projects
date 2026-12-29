// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Kafka;

public sealed class KafkaContainerNetworkTest : IAsyncLifetime
{
	private const string MESSAGE = "Message produced by kcat";

	private const string LISTENER = "kafka:19092";

	private const string DATA_FILE_PATH = "/data/msgs.txt";

	private readonly INetwork _network;

	private readonly KafkaContainer _kafkaContainer;

	private readonly IContainer _kCatContainer;

	public KafkaContainerNetworkTest()
	{
		_network = new NetworkBuilder()
			.Build();

		_kafkaContainer = new KafkaBuilder("confluentinc/cp-kafka:6.1.9@sha256:96954c63c443ea33a3e36a00a8ebcfe43d2b52cc58da1222bf48ba2bd87da61f")
			.WithNetwork(_network)
			.WithListener(LISTENER)
			.Build();

		_kCatContainer = new ContainerBuilder("confluentinc/cp-kcat:8.2.5@sha256:b2529688d209dcd7f18cff27c5352020b4f3338c3d20924f108e7da3365db07d")
			.WithNetwork(_network)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithResourceMapping(Encoding.Default.GetBytes(MESSAGE), FilePath.Of(DATA_FILE_PATH))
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
		_ = await _kCatContainer.ExecAsync(["kcat", "-b", LISTENER, "-t", "msgs", "-P", "-l", DATA_FILE_PATH], TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ExecResult execResult = await _kCatContainer.ExecAsync(["kcat", "-b", LISTENER, "-C", "-t", "msgs", "-c", "1"], TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(MESSAGE, execResult.Stdout.Trim());
	}
}
