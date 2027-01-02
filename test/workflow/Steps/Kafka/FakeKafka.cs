// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;

using Confluent.Kafka;

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>Stands in for the client library: records what was opened and produced, and fails when told to.</summary>
internal sealed class FakeKafka
{
	public List<KafkaConnectionSettings> Connections { get; } = [];

	public List<KafkaProduceRequestV1> Produced { get; } = [];

	public Exception? ConnectFailure { get; init; }

	public Exception? ProduceFailure { get; init; }

	public Exception? ProbeFailure { get; init; }

	/// <summary>Gets the records of the topic, in the order in which they are given out.</summary>
	public List<KafkaRecord> Records { get; } = [];

	/// <summary>Gets the committed offset of each partition, which a later subscription starts from.</summary>
	public ConcurrentDictionary<int, long> Committed { get; } = new();

	/// <summary>Gets every commit.</summary>
	public ConcurrentQueue<(int Partition, long Offset)> Commits { get; } = new();

	public List<KafkaSource> Sources { get; } = [];

	public Exception? SubscribeFailure { get; set; }

	/// <summary>Gets or sets what the next call of <c>Consume</c> throws, once.</summary>
	public Exception? ConsumeFailure { get; set; }

	public KafkaException? Error { get; set; }

	private int _polls;
	private volatile bool _paused;

	/// <summary>Gets how often a subscription was polled.</summary>
	public int Polls => Volatile.Read(ref _polls);

	public bool Paused => _paused;

	/// <summary>Gets the partitions that are paused also when the others are not.</summary>
	public IReadOnlySet<int> Stopped => _stopped;

	private volatile HashSet<int> _stopped = [];
	private readonly ConcurrentQueue<int> _revocations = new();

	/// <summary>Takes a partition away and gives it back in the next poll, as a rebalance does.</summary>
	public void Revoke(int partition) => _revocations.Enqueue(partition);

	/// <summary>Gets what was written to other topics, in order.</summary>
	public ConcurrentQueue<(string Topic, KafkaRecord Record)> Forwarded { get; } = new();

	public Exception? ForwardFailure { get; set; }

	/// <summary>Gets or sets whether records are given out also while paused, as of a partition that was assigned after the pause.</summary>
	public bool IgnoresPause { get; set; }

	/// <summary>Adds a record to partition 0, or to the one given.</summary>
	public void Add(string value = "{}", int partition = 0, string? key = null, Dictionary<string, string>? headers = null)
	{
		lock (Records)
		{
			long offset = Records.Count(record => record.Partition == partition);
			headers ??= new Dictionary<string, string> { ["goldbull-message-id"] = $"m-{partition}-{offset}" };
			Records.Add(new KafkaRecord(
				partition, offset, key is null ? null : Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value),
				[.. headers.Select(static header => (header.Key, (byte[]?)Encoding.UTF8.GetBytes(header.Value)))], null));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The consumer owns the subscription and disposes it.")]
	public Task<IKafkaSubscription> SubscribeAsync(KafkaConnectionSettings settings, KafkaSource source, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Connections.Add(settings);
		Sources.Add(source);
		return SubscribeFailure is null
			? Task.FromResult<IKafkaSubscription>(new Subscription(this))
			: Task.FromException<IKafkaSubscription>(SubscribeFailure);
	}

	/// <summary>Gets how many links were closed.</summary>
	public int DisposedLinks { get; private set; }

	/// <summary>Gets or sets whether the links opened so far can still be used.</summary>
	public bool LinksOpen { get; set; } = true;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector owns the link; it holds nothing.")]
	public Task<IKafkaLink> ConnectAsync(KafkaConnectionSettings settings, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Connections.Add(settings);
		return ConnectFailure is null ? Task.FromResult<IKafkaLink>(new Link(this)) : Task.FromException<IKafkaLink>(ConnectFailure);
	}

	// Reads the records from the committed offsets on, as a member that joins its group does
	private sealed class Subscription(FakeKafka kafka) : IKafkaSubscription
	{
		private readonly Dictionary<int, long> _positions = new(kafka.Committed);
		private readonly List<int> _revoked = [];

		public KafkaRecord? Consume(TimeSpan timeout)
		{
			_ = Interlocked.Increment(ref kafka._polls);
			if (kafka.ConsumeFailure is { } failure)
			{
				kafka.ConsumeFailure = null;
				throw failure;
			}

			while (kafka._revocations.TryDequeue(out int partition))
			{
				_revoked.Add(partition);
				_positions[partition] = kafka.Committed.GetValueOrDefault(partition);
			}

			KafkaRecord? next = null;
			if (!kafka._paused || kafka.IgnoresPause)
			{
				lock (kafka.Records)
				{
					next = kafka.Records.FirstOrDefault(record => (kafka.IgnoresPause || !kafka._stopped.Contains(record.Partition))
						&& record.Offset >= _positions.GetValueOrDefault(record.Partition));
				}
			}

			if (next is null)
			{
				// As the client does, it waits the whole timeout for a record
				Thread.Sleep(timeout);
				return null;
			}

			_positions[next.Partition] = next.Offset + 1;
			return next;
		}

		public void SetPaused(bool all, IReadOnlySet<int> stopped)
		{
			kafka._paused = all;
			kafka._stopped = [.. stopped];
		}

		public IReadOnlyCollection<int> TakeRevoked()
		{
			int[] taken = [.. _revoked];
			_revoked.Clear();
			return taken;
		}

		public void Rewind(KafkaRecord record) => _positions[record.Partition] = record.Offset;

		public void Commit(IReadOnlyCollection<(int Partition, long Offset)> offsets)
		{
			foreach ((int partition, long offset) in offsets)
			{
				kafka.Committed[partition] = offset;
				kafka.Commits.Enqueue((partition, offset));
			}
		}

		public KafkaException? TakeError()
		{
			KafkaException? error = kafka.Error;
			kafka.Error = null;
			return error;
		}

		public string ReadIdScope() => "topic-id";

		public void Dispose() => kafka._paused = false;
	}

	private sealed class Link(FakeKafka kafka) : IKafkaLink
	{
		public bool IsOpen => kafka.LinksOpen;

		public Task<KafkaProduceResultV1> ProduceAsync(KafkaProduceRequestV1 request, CancellationToken cancellationToken)
		{
			if (kafka.ProduceFailure is not null)
			{
				return Task.FromException<KafkaProduceResultV1>(kafka.ProduceFailure);
			}

			kafka.Produced.Add(request);
			return Task.FromResult(new KafkaProduceResultV1(request.Topic, 0, kafka.Produced.Count - 1, request.MessageId));
		}

		public Task ForwardAsync(string topic, KafkaRecord record, CancellationToken cancellationToken)
		{
			if (kafka.ForwardFailure is { } failure)
			{
				kafka.ForwardFailure = null;
				return Task.FromException(failure);
			}

			kafka.Forwarded.Enqueue((topic, record));
			return Task.CompletedTask;
		}

		public Task ProbeAsync(CancellationToken cancellationToken)
			=> kafka.ProbeFailure is null ? Task.CompletedTask : Task.FromException(kafka.ProbeFailure);

		public ValueTask DisposeAsync()
		{
			kafka.DisposedLinks++;
			return ValueTask.CompletedTask;
		}
	}
}
