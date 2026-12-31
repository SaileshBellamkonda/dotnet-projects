// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The produce step against an Apache Kafka broker: what arrives is what the request says.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaProduceBrokerTests(KafkaBrokerFixture broker) : IClassFixture<KafkaBrokerFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(null)]
	[InlineData("order-7")]
	public async Task ProduceV1Async_AcceptedRecord_Arrives(string? key)
	{
		string servers = broker.RequireBootstrapServers();
		string topic = $"orders-{Guid.NewGuid():N}";
		await using ServiceProvider provider = KafkaStepsHost.Services(
			null,
			static options =>
			{
				options.AllowedDestinations.Add("orders-*");
				options.AllowPlaintext = true;
			},
			KafkaStepsHost.Plaintext(servers));

		KafkaProduceResultV1 result = await provider.ProduceAsync(new KafkaProduceRequestV1(
			KafkaStepsHost.NAME, topic, "{\"id\":1}", "id-1", key, new Dictionary<string, string> { ["tenant"] = "a" })).ConfigureAwait(true);

		using IConsumer<string?, string> consumer = new ConsumerBuilder<string?, string>(
			new ConsumerConfig { BootstrapServers = servers, GroupId = topic, EnableAutoCommit = false }).Build();
		consumer.Assign(new TopicPartitionOffset(topic, result.Partition, result.Offset));
		ConsumeResult<string?, string> received = consumer.Consume(TimeSpan.FromSeconds(60));

		Assert.NotNull(received);
		Assert.Equal((key, "{\"id\":1}"), (received.Message.Key, received.Message.Value));
		Assert.Equal("id-1", Encoding.UTF8.GetString(received.Message.Headers.GetLastBytes("goldbull-message-id")));
		Assert.Equal("a", Encoding.UTF8.GetString(received.Message.Headers.GetLastBytes("tenant")));
		Token.ThrowIfCancellationRequested();
	}

	// The broker refuses the name, which the allow list admits
	[Fact]
	public async Task ProduceV1Async_TopicThatTheBrokerRefuses_Fails()
	{
		await using ServiceProvider provider = Services(broker.RequireBootstrapServers());

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.ProduceAsync(
			new KafkaProduceRequestV1(KafkaStepsHost.NAME, "orders-not allowed!", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(KafkaStepsHost.NAME, failure.Message, StringComparison.Ordinal);
	}

	// The broker takes the topic and refuses the record, which is larger than the topic allows
	[Fact]
	public async Task ProduceV1Async_RecordThatTheTopicRefuses_Fails()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = $"orders-{Guid.NewGuid():N}";
		using (IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = servers }).Build())
		{
			await admin.CreateTopicsAsync([new TopicSpecification
			{
				Name = topic,
				NumPartitions = 1,
				ReplicationFactor = 1,
				Configs = new Dictionary<string, string> { ["max.message.bytes"] = "200" },
			}]).ConfigureAwait(true);
		}

		await using ServiceProvider provider = Services(servers);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.ProduceAsync(new KafkaProduceRequestV1(KafkaStepsHost.NAME, topic, new string('x', 2_000), "id-1"))).ConfigureAwait(true);

		Assert.Contains("MsgSizeTooLarge", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ProduceConnectionTester_AgainstTheBroker_Succeeds()
	{
		await using ServiceProvider provider = Services(broker.RequireBootstrapServers());
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "kafka");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(KafkaStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.True(result.Succeeded, result.Reason.ToString());
	}

	private static ServiceProvider Services(string servers) => KafkaStepsHost.Services(
		null,
		static options =>
		{
			options.AllowedDestinations.Add("orders-*");
			options.AllowPlaintext = true;
		},
		KafkaStepsHost.Plaintext(servers));
}
