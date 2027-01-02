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

	// Longer than the backoff many times over: what the store could not take is neither lost nor dead lettered
	[Fact]
	public async Task Consumer_StoreOutage_DeadLettersNothingAndLosesNothing()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers).ConfigureAwait(true);
		StoreOutage outage = new() { Active = true };
		KafkaConsumerHost host = await StartAsync(servers, topic, deadLetterTopic: $"{topic}.dead", outage: outage).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await ProduceAsync(servers, topic, "a", "b", "c").ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => outage.Calls > 30).ConfigureAwait(true);
		Assert.Equal(Offset.Unset.Value, Committed(servers, topic));

		outage.Active = false;

		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic) == 3).ConfigureAwait(true);
		Assert.NotNull(await host.InstanceAsync("a").ConfigureAwait(true));
		Assert.NotNull(await host.InstanceAsync("b").ConfigureAwait(true));
		Assert.NotNull(await host.InstanceAsync("c").ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_RejectedRecord_GoesToTheDeadLetterTopicWithItsReason()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers).ConfigureAwait(true);
		string dead = await TopicAsync(servers).ConfigureAwait(true);
		await WriteAsync(servers, topic, "not json", 0, "a").ConfigureAwait(true);

		KafkaConsumerHost host = await StartAsync(servers, topic, deadLetterTopic: dead).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic) == 1).ConfigureAwait(true);
		using IConsumer<Ignore, string> consumer = new ConsumerBuilder<Ignore, string>(
			new ConsumerConfig { BootstrapServers = servers, GroupId = dead, EnableAutoCommit = false }).Build();
		consumer.Assign(new TopicPartitionOffset(dead, 0, Offset.Beginning));
		ConsumeResult<Ignore, string> received = consumer.Consume(TimeSpan.FromSeconds(60));
		Assert.NotNull(received);
		Assert.Equal("not json", received.Message.Value);
		Assert.Equal("a", Encoding.UTF8.GetString(received.Message.Headers.GetLastBytes("goldbull-message-id")));
		Assert.NotEmpty(received.Message.Headers.GetLastBytes("goldbull-dead-letter-reason"));
	}

	// The broker says so with its own code, which the client passes on
	[Fact]
	public async Task Consumer_DeadLetterTooLargeForItsTopic_StopsThePartition()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers).ConfigureAwait(true);
		string dead = await TopicAsync(servers, maxMessageBytes: 200).ConfigureAwait(true);
		await WriteAsync(servers, topic, new string('x', 2_000), 0, "a").ConfigureAwait(true);

		KafkaConsumerHost host = await StartAsync(servers, topic, deadLetterTopic: dead).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => host.Log.Text.Contains("stopped partition 0", StringComparison.Ordinal)).ConfigureAwait(true);
		Assert.Contains("MsgSizeTooLarge", host.Log.Text, StringComparison.Ordinal);
		Assert.Equal(Offset.Unset.Value, Committed(servers, topic));
	}

	// With the records fetched ahead of a consumer that fills up and empties again all the time, none may be lost on the way
	[Fact]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "Sent without waiting for each one, and flushed once.")]
	public async Task Consumer_BacklogAtTheDefaultConcurrency_DispatchesEveryRecord()
	{
		const int COUNT = 2_000;
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers, partitions: 3).ConfigureAwait(true);
		using (IProducer<Null, string> producer = new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = servers }).Build())
		{
			for (int index = 0; index < COUNT; index++)
			{
				Headers headers = [];
				headers.Add("goldbull-message-id", Encoding.UTF8.GetBytes(index.ToString(CultureInfo.InvariantCulture)));
				producer.Produce(new TopicPartition(topic, index % 3), new Message<Null, string> { Value = "{}", Headers = headers });
			}

			Assert.Equal(0, producer.Flush(TimeSpan.FromSeconds(60)));
		}

		RecordingProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			options =>
			{
				options.Topic = topic;
				options.GroupId = topic;
			},
			KafkaStepsHost.Plaintext(servers),
			allowPlaintext: true,
			processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		// A lost record shows as committed offsets that reach the end while ids are missing
		await KafkaConsumerHost.UntilAsync(
			() => Committed(servers, topic) + Committed(servers, topic, partition: 1) + Committed(servers, topic, partition: 2) == COUNT)
			.ConfigureAwait(true);

		Assert.Equal(COUNT, processor.Ids.Count);
	}

	// Pausing one partition of the real client leaves the others
	[Fact]
	public async Task Consumer_RejectedRecordWithoutADeadLetterTopic_LeavesTheOtherPartitionRunning()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers, partitions: 2).ConfigureAwait(true);
		await WriteAsync(servers, topic, "not json", 0, "poison").ConfigureAwait(true);
		KafkaConsumerHost host = await StartAsync(servers, topic).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => host.Log.Text.Contains("stopped partition 0", StringComparison.Ordinal)).ConfigureAwait(true);

		await WriteAsync(servers, topic, "{}", 1, "b", "c").ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic, partition: 1) == 2).ConfigureAwait(true);
		Assert.Equal(Offset.Unset.Value, Committed(servers, topic));
	}

	// A second member joins, so the group takes partitions from the first: every record is still handled and committed
	[Fact]
	public async Task Consumer_SecondMemberJoins_EveryRecordIsHandledAndCommitted()
	{
		string servers = broker.RequireBootstrapServers();
		string topic = await TopicAsync(servers, partitions: 2).ConfigureAwait(true);
		KafkaConsumerHost first = await StartAsync(servers, topic).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable firstDisposal = first.ConfigureAwait(true);
		await ProduceAsync(servers, topic, "a", "b").ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic) == 2).ConfigureAwait(true);

		KafkaConsumerHost second = await StartAsync(servers, topic).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(true);
		await ProduceAsync(servers, topic, "c", "d").ConfigureAwait(true);
		await WriteAsync(servers, topic, "{}", 1, "e", "f").ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => Committed(servers, topic) == 4 && Committed(servers, topic, partition: 1) == 2).ConfigureAwait(true);
	}

	private static Task<KafkaConsumerHost> StartAsync(string servers, string topic, string deadLetterTopic = "", StoreOutage? outage = null)
		=> KafkaConsumerHost.StartAsync(
			options =>
			{
				options.Topic = topic;
				options.GroupId = topic;
				options.DeadLetterTopic = deadLetterTopic;
				options.Trigger.MaxConcurrency = 1;
			},
			KafkaStepsHost.Plaintext(servers),
			allowPlaintext: true,
			outage: outage);

	private static async Task<string> TopicAsync(string servers, int partitions = 1, int? maxMessageBytes = null)
	{
		string topic = $"orders-{Guid.NewGuid():N}";
		using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = servers }).Build();
		await admin.CreateTopicsAsync([new TopicSpecification { Name = topic, NumPartitions = partitions, ReplicationFactor = 1,
			Configs = maxMessageBytes is { } bytes
				? new Dictionary<string, string> { ["max.message.bytes"] = bytes.ToString(CultureInfo.InvariantCulture) }
				: [],
		}]).ConfigureAwait(true);
		return topic;
	}

	private static Task ProduceAsync(string servers, string topic, params string?[] ids) => WriteAsync(servers, topic, "{}", 0, ids);

	private static async Task WriteAsync(string servers, string topic, string value, int partition, params string?[] ids)
	{
		using IProducer<Null, string> producer = new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = servers }).Build();
		foreach (string? id in ids)
		{
			Headers headers = [];
			if (id is not null)
			{
				headers.Add("goldbull-message-id", Encoding.UTF8.GetBytes(id));
			}

			_ = await producer.ProduceAsync(new TopicPartition(topic, partition), new Message<Null, string> { Value = value, Headers = headers }, Token).ConfigureAwait(true);
		}
	}

	private static long Committed(string servers, string topic, int partition = 0)
	{
		using IConsumer<Ignore, Ignore> consumer = new ConsumerBuilder<Ignore, Ignore>(new ConsumerConfig { BootstrapServers = servers, GroupId = topic }).Build();
		return consumer.Committed([new TopicPartition(topic, partition)], TimeSpan.FromSeconds(30))[0].Offset.Value;
	}
}
