// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>Stands in for the client library: records what was opened and produced, and fails when told to.</summary>
internal sealed class FakeKafka
{
	public List<KafkaConnectionSettings> Connections { get; } = [];

	public List<KafkaProduceRequestV1> Produced { get; } = [];

	public Exception? ConnectFailure { get; init; }

	public Exception? ProduceFailure { get; init; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector owns the link; it holds nothing.")]
	public Task<IKafkaLink> ConnectAsync(KafkaConnectionSettings settings, CancellationToken cancellationToken)
	{
		Connections.Add(settings);
		return ConnectFailure is null ? Task.FromResult<IKafkaLink>(new Link(this)) : Task.FromException<IKafkaLink>(ConnectFailure);
	}

	private sealed class Link(FakeKafka kafka) : IKafkaLink
	{
		public bool IsOpen => true;

		public Task<KafkaProduceResultV1> ProduceAsync(KafkaProduceRequestV1 request, CancellationToken cancellationToken)
		{
			if (kafka.ProduceFailure is not null)
			{
				return Task.FromException<KafkaProduceResultV1>(kafka.ProduceFailure);
			}

			kafka.Produced.Add(request);
			return Task.FromResult(new KafkaProduceResultV1(request.Topic, 0, kafka.Produced.Count - 1, request.MessageId));
		}

		public Task ProbeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
