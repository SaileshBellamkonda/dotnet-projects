// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The consumer against an Apache Kafka broker, over the in-memory workflow store.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaConsumerBrokerTests(KafkaBrokerFixture broker) : IClassFixture<KafkaBrokerFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The records exist before the group does, and one at a time goes through pause and resume of the real client
	[Fact]
	public async Task Consumer_RecordsFromBeforeItsFirstCommit_StartWorkflowsAndAreCommitted()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers).ConfigureAwait(true);
		await ProduceAsync(servers, topic, "a", "b", "c").ConfigureAwait(true);

		KafkaConsumerHost host = await StartAsync(servers, topic).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(async () => await host.InstanceAsync("c").ConfigureAwait(true) is not null).ConfigureAwait(true);
		Assert.NotNull(await host.InstanceAsync("a").ConfigureAwait(true));
		Assert.NotNull(await host.InstanceAsync("b").ConfigureAwait(true));
		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic) == 3).ConfigureAwait(true);
	}

	// Without an id of its own a record is named by the id of the topic and its place
	[Fact]
	public async Task Consumer_RecordWithoutAMessageId_IsNamedByTheTopicIdAndItsPlace()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers).ConfigureAwait(true);
		await ProduceAsync(servers, topic, (string?)null).ConfigureAwait(true);
		using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = servers }).Build();
		DescribeTopicsResult described = await admin.DescribeTopicsAsync(TopicCollection.OfTopicNames([topic])).ConfigureAwait(true);

		KafkaConsumerHost host = await StartAsync(servers, topic).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(
			async () => await host.InstanceAsync($"{described.TopicDescriptions[0].TopicId}:{topic}-0-0").ConfigureAwait(true) is not null).ConfigureAwait(true);
	}

	private static Task<KafkaConsumerHost> StartAsync(string servers, string topic) => KafkaConsumerHost.StartAsync(
		options =>
		{
			options.Topic = topic;
			options.GroupId = topic;
			options.Trigger.MaxConcurrency = 1;
		},
		KafkaStepsHost.Plaintext(servers),
		allowPlaintext: true);

	private static async Task<string> TopicAsync(string servers)
	{
		string topic = $"orders-{Guid.NewGuid():N}";
		using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = servers }).Build();
		await admin.CreateTopicsAsync([new TopicSpecification { Name = topic, NumPartitions = 1, ReplicationFactor = 1 }]).ConfigureAwait(true);
		return topic;
	}

	private static async Task ProduceAsync(string servers, string topic, params string?[] ids)
	{
		using IProducer<Null, string> producer = new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = servers }).Build();
		foreach (string? id in ids)
		{
			Headers headers = [];
			if (id is not null)
			{
				headers.Add("goldbull-message-id", Encoding.UTF8.GetBytes(id));
			}

			_ = await producer.ProduceAsync(topic, new Message<Null, string> { Value = "{}", Headers = headers }, Token).ConfigureAwait(true);
		}
	}

	private static long Committed(string servers, string topic)
	{
		using IConsumer<Ignore, Ignore> consumer = new ConsumerBuilder<Ignore, Ignore>(new ConsumerConfig { BootstrapServers = servers, GroupId = topic }).Build();
		return consumer.Committed([new TopicPartition(topic, 0)], TimeSpan.FromSeconds(30))[0].Offset.Value;
	}
}
