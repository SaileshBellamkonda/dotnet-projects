// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>An open producer of one cluster, which the tests replace.</summary>
internal interface IKafkaLink : IAsyncDisposable
{
	/// <summary>Gets whether the link can still be used.</summary>
	bool IsOpen { get; }

	/// <summary>Produces a record and waits until the cluster has persisted it.</summary>
	/// <param name="request">The topic and the record.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns where the record was written.</returns>
	Task<KafkaProduceResultV1> ProduceAsync(KafkaProduceRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Writes a record that was read to another topic, as it is, and waits until the cluster has persisted it.</summary>
	/// <param name="topic">The topic to write to.</param>
	/// <param name="record">The key, value and headers.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the record is persisted.</returns>
	Task ForwardAsync(string topic, KafkaRecord record, CancellationToken cancellationToken);

	/// <summary>Asks the cluster for its metadata, without producing anything.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the cluster has answered.</returns>
	Task ProbeAsync(CancellationToken cancellationToken);
}
