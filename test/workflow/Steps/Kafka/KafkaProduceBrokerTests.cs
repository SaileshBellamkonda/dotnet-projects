// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Confluent.Kafka;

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
		using ServiceProvider provider = KafkaStepsHost.Services(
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
}
