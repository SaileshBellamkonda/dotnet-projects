// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>While the workflow store is away nothing more is taken, and after a rebalance nothing is committed for what was taken away.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaConsumerPauseTests
{
	[Fact]
	public async Task Consumer_WhileTheProcessorHolds_PausesKeepsPollingAndTakesNothing()
	{
		FakeKafka kafka = new();
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await KafkaConsumerHost.UntilAsync(() => kafka.Paused).ConfigureAwait(true);
		kafka.Add();
		await PollsAsync(kafka).ConfigureAwait(true);
		Assert.Single(processor.Received);

		processor.Hold.SetResult();
		processor.Hold = null;

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2 && !kafka.Paused).ConfigureAwait(true);
	}

	// The partition is read again by whoever has it now, so what this member had under way settles nothing
	[Fact]
	public async Task Consumer_RevokedPartition_IsNotCommitted()
	{
		FakeKafka kafka = new();
		kafka.Add(partition: 0);
		kafka.Add(partition: 1);
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.Trigger.MaxConcurrency = 2, kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);

		kafka.Revoke(0);
		await PollsAsync(kafka).ConfigureAwait(true);
		processor.Settle("m-0-0");
		processor.Settle("m-1-0");

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.ContainsKey(1)).ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 3).ConfigureAwait(true);
		Assert.False(kafka.Committed.ContainsKey(0));
		processor.Settle("m-0-0");
		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 1).ConfigureAwait(true);
	}

	// A partition that comes back is read from the committed offset, so a stopped one meets its record again
	[Fact]
	public async Task Consumer_RevokedStoppedPartition_IsReadAgain()
	{
		FakeKafka kafka = new();
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);
		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);
		await KafkaConsumerHost.UntilAsync(() => kafka.Stopped.Contains(0)).ConfigureAwait(true);

		kafka.Revoke(0);

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2 && kafka.Stopped.Count == 0).ConfigureAwait(true);
	}

	private static Task PollsAsync(FakeKafka kafka)
	{
		int polls = kafka.Polls;
		return KafkaConsumerHost.UntilAsync(() => kafka.Polls > polls + 5);
	}
}
