// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Kafka;

public sealed class KafkaContainerRegistryTest : IAsyncLifetime
{
	private const string SCHEMA = @"
	{
		""$schema"": ""http://json-schema.org/draft-04/schema#"",
		""title"": ""User"",
		""type"": ""object"",
		""additionalProperties"": false,
		""properties"": {
			""FirstName"": {
				""type"": [""null"", ""string""]
			},
			""LastName"": {
				""type"": [""null"", ""string""]
			}
		}
	}";

	private const ushort REST_PORT = 8085;

	private const string SCHEMA_REGISTRY_NETWORK_ALIAS = "schema-registry";

	private const string LISTENER = "kafka:19092";

	private readonly INetwork _network;

	private readonly KafkaContainer _kafkaContainer;

	private readonly IContainer _schemaRegistryContainer;

	public KafkaContainerRegistryTest()
	{
		_network = new NetworkBuilder()
			.Build();

		_kafkaContainer = new KafkaBuilder("confluentinc/cp-kafka:6.1.9@sha256:96954c63c443ea33a3e36a00a8ebcfe43d2b52cc58da1222bf48ba2bd87da61f")
			.WithNetwork(_network)
			.WithListener(LISTENER)
			.Build();

		_schemaRegistryContainer = new ContainerBuilder("confluentinc/cp-schema-registry:6.1.9@sha256:910a2f0b74b4b4155edb63bf7955b81b3998e5fddd5fb06bc671034f83cf7a2d")
			.WithPortBinding(REST_PORT, true)
			.WithNetwork(_network)
			.WithNetworkAliases(SCHEMA_REGISTRY_NETWORK_ALIAS)
			.WithEnvironment("SCHEMA_REGISTRY_LISTENERS", "http://0.0.0.0:" + REST_PORT)
			.WithEnvironment("SCHEMA_REGISTRY_KAFKASTORE_SECURITY_PROTOCOL", "PLAINTEXT")
			.WithEnvironment("SCHEMA_REGISTRY_KAFKASTORE_BOOTSTRAP_SERVERS", "PLAINTEXT://" + LISTENER)
			.WithEnvironment("SCHEMA_REGISTRY_HOST_NAME", SCHEMA_REGISTRY_NETWORK_ALIAS)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPort(REST_PORT).ForPath("/subjects")))
			.Build();
	}

	public async ValueTask InitializeAsync()
	{
		await _kafkaContainer.StartAsync()
			.ConfigureAwait(false);

		await _schemaRegistryContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await _kafkaContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _schemaRegistryContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _network.DisposeAsync()
			.ConfigureAwait(false);
	}

	// The schema registry image holds components under the Confluent Enterprise License, which needs a subscription, so
	// this test does not run unless it is asked for. It is also the only one that starts that image.
	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConsumerReturnsProducerMessage()
	{
		// Given
		const string topic = "user";

#pragma warning disable CS0618 // The copied code uses the obsolete member.
		var subject = SubjectNameStrategy.Topic.ConstructValueSubjectName(topic);
#pragma warning restore CS0618

		var bootstrapServer = _kafkaContainer.GetBootstrapAddress();

		var producerConfig = new ProducerConfig();
		producerConfig.BootstrapServers = bootstrapServer;

		var consumerConfig = new ConsumerConfig();
		consumerConfig.BootstrapServers = bootstrapServer;
		consumerConfig.GroupId = "sample-consumer";
		consumerConfig.AutoOffsetReset = AutoOffsetReset.Earliest;

		var message = new Message<string, User>();
		message.Value = new User("John", "Doe");

		var schemaRegistryConfig = new SchemaRegistryConfig();
		schemaRegistryConfig.Url = new UriBuilder(Uri.UriSchemeHttp, _schemaRegistryContainer.Hostname, _schemaRegistryContainer.GetMappedPublicPort(REST_PORT)).ToString();

		// When
		using var schemaRegistry = new CachedSchemaRegistryClient(schemaRegistryConfig);
		_ = await schemaRegistry.RegisterSchemaAsync(subject, new Schema(SCHEMA, SchemaType.Json))
			.ConfigureAwait(true);

		using var producer = new ProducerBuilder<string, User>(producerConfig)
			.SetValueSerializer(new JsonSerializer<User>(schemaRegistry))
			.Build();

		_ = await producer.ProduceAsync(topic, message, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using var consumer = new ConsumerBuilder<string, User>(consumerConfig)
			.SetValueDeserializer(new JsonDeserializer<User>().AsSyncOverAsync())
			.Build();

		consumer.Subscribe(topic);

		var result = consumer.Consume(TimeSpan.FromSeconds(15));

		// Then
		Assert.NotNull(result);
		Assert.Equal(message.Value, result.Message.Value);
	}

	[UsedImplicitly]
	private sealed record User(string FirstName, string LastName);
}
