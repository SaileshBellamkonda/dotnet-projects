// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>A subscription over one consumer of the Kafka client, which commits only what it is told to.</summary>
internal sealed class KafkaClientSubscription : IKafkaSubscription
{
	private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);

	private readonly IConsumer<byte[], byte[]> _consumer;
	private readonly string _topic;

	// Filled and taken on the thread that polls
	private readonly List<int> _revoked = [];

	private readonly KafkaPauses _pauses = new();

	private KafkaException? _error;
	private string? _idScope;

	private KafkaClientSubscription(KafkaConnectionSettings settings, KafkaSource source)
	{
		_topic = source.Topic;

		// Without a log handler the native library writes to standard error, past the logging of the host and its redaction
		_consumer = new ConsumerBuilder<byte[], byte[]>(Configure(settings, source))
			.SetLogHandler(static (_, _) => { })
			.SetErrorHandler((_, error) => Interlocked.Exchange(ref _error, new KafkaException(error)))
			.SetPartitionsAssignedHandler((_, _) =>
			{
				// The topic of this name may be another one by now
				_idScope = null;
				_pauses.Clear();
			})
			// Also called for partitions that are lost
			.SetPartitionsRevokedHandler((_, partitions) =>
			{
				_revoked.AddRange(partitions.Select(static partition => partition.Partition.Value));
				_pauses.Clear();
			})
			.Build();
	}

	/// <summary>Gives the configuration of the consumer of a source.</summary>
	/// <param name="settings">The settings of the connection.</param>
	/// <param name="source">The topic and group.</param>
	/// <returns>The configuration: the client commits no offset on its own.</returns>
	public static ConsumerConfig Configure(KafkaConnectionSettings settings, KafkaSource source) => new(KafkaClientLink.Client(settings))
	{
		GroupId = source.GroupId,
		AutoOffsetReset = source.AutoOffsetReset,
		EnableAutoCommit = false,
		EnableAutoOffsetStore = false,
	};

	/// <summary>Joins the group and subscribes to the topic. The client connects in the background.</summary>
	/// <param name="settings">The settings.</param>
	/// <param name="source">The topic and group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the subscription.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the subscription and disposes it.")]
	public static Task<IKafkaSubscription> OpenAsync(KafkaConnectionSettings settings, KafkaSource source, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		KafkaClientSubscription subscription = new(settings, source);
		subscription._consumer.Subscribe(source.Topic);
		return Task.FromResult<IKafkaSubscription>(subscription);
	}

	/// <inheritdoc/>
	public KafkaRecord? Consume(TimeSpan timeout)
	{
		ConsumeResult<byte[], byte[]>? result = _consumer.Consume(timeout);
		if (result?.Message is not { } message)
		{
			return null;
		}

		return new KafkaRecord(
			result.Partition.Value,
			result.Offset.Value,
			message.Key,
			message.Value,
			[.. (message.Headers ?? []).Select(static header => (header.Key, (byte[]?)header.GetValueBytes()))],
			message.Timestamp.Type == TimestampType.NotAvailable ? null : new DateTimeOffset(message.Timestamp.UtcDateTime));
	}

	/// <inheritdoc/>
	public void SetPaused(bool all, IReadOnlySet<int> stopped)
	{
		(IReadOnlyList<int> pause, IReadOnlyList<int> resume) =
			_pauses.Change(_consumer.Assignment.Select(static partition => partition.Partition.Value), all, stopped);
		if (pause.Count > 0)
		{
			_consumer.Pause(pause.Select(partition => new TopicPartition(_topic, partition)));
		}

		if (resume.Count > 0)
		{
			_consumer.Resume(resume.Select(partition => new TopicPartition(_topic, partition)));
		}
	}

	/// <inheritdoc/>
	public IReadOnlyCollection<int> TakeRevoked()
	{
		int[] taken = [.. _revoked];
		_revoked.Clear();
		return taken;
	}

	/// <inheritdoc/>
	public void Rewind(KafkaRecord record) => _consumer.Seek(new TopicPartitionOffset(_topic, record.Partition, record.Offset));

	/// <inheritdoc/>
	public void Commit(IReadOnlyCollection<(int Partition, long Offset)> offsets)
		=> _consumer.Commit(offsets.Select(next => new TopicPartitionOffset(_topic, next.Partition, next.Offset)));

	/// <inheritdoc/>
	public KafkaException? TakeError() => Interlocked.Exchange(ref _error, null);

	/// <inheritdoc/>
	public string ReadIdScope() => _idScope ??= ReadIdScopeAsync().GetAwaiter().GetResult();

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Leaving the group can fail; the broker then drops the member itself.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "Leaving the group can fail; the broker then drops the member itself.")]
	public void Dispose()
	{
		try
		{
			_consumer.Close();
		}
		catch (Exception)
		{
			// Nothing is left to do with it
		}

		_consumer.Dispose();
	}

	// No cancellation token: the admin client takes none, and each request has its own time limit.
	private async Task<string> ReadIdScopeAsync()
	{
		using IAdminClient admin = new DependentAdminClientBuilder(_consumer.Handle).Build();
		DescribeTopicsResult topics = await admin.DescribeTopicsAsync(
			TopicCollection.OfTopicNames([_topic]), new DescribeTopicsOptions { RequestTimeout = _requestTimeout }).ConfigureAwait(false);
		Uuid id = topics.TopicDescriptions[0].TopicId;
		if (id.MostSignificantBits != 0 || id.LeastSignificantBits != 0)
		{
			return id.ToString();
		}

		// A broker older than topic ids
		DescribeClusterResult cluster = await admin.DescribeClusterAsync(new DescribeClusterOptions { RequestTimeout = _requestTimeout })
			.ConfigureAwait(false);
		return cluster.ClusterId;
	}
}
