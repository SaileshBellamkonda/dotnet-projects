// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>
/// An offset is committed only when every earlier record of its partition is settled, so no record is skipped after a restart. A commit names the
/// next record to read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaConsumerCommitTests
{
	[Fact]
	public async Task Commit_RecordsSettledOutOfOrder_WaitsForTheEarliest()
	{
		(FakeKafka kafka, ScriptedProcessor processor) = Topic(3);
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 3).ConfigureAwait(true);

		processor.Settle("m-0-2");
		processor.Settle("m-0-1");
		await PollsAsync(kafka).ConfigureAwait(true);
		Assert.Empty(kafka.Commits);

		processor.Settle("m-0-0");

		await KafkaConsumerHost.UntilAsync(() => !kafka.Commits.IsEmpty).ConfigureAwait(true);
		Assert.Equal((0, 3L), Assert.Single(kafka.Commits));
	}

	[Fact]
	public async Task Commit_RestartAfterLaterRecordsSettled_ReadsTheUnsettledOneAgain()
	{
		(FakeKafka kafka, ScriptedProcessor processor) = Topic(3);
		KafkaConsumerHost first = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using (first.ConfigureAwait(true))
		{
			await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 3).ConfigureAwait(true);
			processor.Settle("m-0-0");
			processor.Settle("m-0-2");
			await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 1).ConfigureAwait(true);
		}

		ScriptedProcessor again = new();
		KafkaConsumerHost second = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: again).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => again.Received.Count == 2).ConfigureAwait(true);
		Assert.Equal(["m-0-1", "m-0-2"], again.Received.Select(static message => message.MessageId!).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task Commit_StoppedBeforeTheFirstOne_CommitsNothing()
	{
		(FakeKafka kafka, ScriptedProcessor processor) = Topic(2);
		KafkaConsumerHost first = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using (first.ConfigureAwait(true))
		{
			await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		}

		Assert.Empty(kafka.Commits);
	}

	// A rejected record is not passed over: it stays uncommitted and so does everything after it
	[Fact]
	public async Task Commit_RejectedRecord_IsNotCommitted()
	{
		(FakeKafka kafka, ScriptedProcessor processor) = Topic(3);
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 3).ConfigureAwait(true);

		processor.Settle("m-0-0");
		processor.Settle("m-0-1", WorkflowTriggerOutcome.Rejected);
		processor.Settle("m-0-2");

		await PollsAsync(kafka).ConfigureAwait(true);
		Assert.Equal(1, kafka.Committed.GetValueOrDefault(0));
	}

	[Theory]
	[InlineData(WorkflowTriggerOutcome.Accepted)]
	[InlineData(WorkflowTriggerOutcome.Duplicate)]
	[InlineData(WorkflowTriggerOutcome.Filtered)]
	public async Task Commit_SettledRecordOfEachPartition_IsCommitted(WorkflowTriggerOutcome outcome)
	{
		FakeKafka kafka = new();
		kafka.Add(partition: 0);
		kafka.Add(partition: 1);
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);

		processor.Settle("m-0-0", outcome);
		processor.Settle("m-1-0", outcome);

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.Count == 2).ConfigureAwait(true);
		Assert.Equal((1L, 1L), (kafka.Committed[0], kafka.Committed[1]));
	}

	// The processor only returns a settled outcome, so a dispatch that throws says nothing about the record: it is read again
	[Fact]
	public async Task Commit_DispatchThatThrows_SubscribesAgainAndReadsTheRecordAgain()
	{
		(FakeKafka kafka, ScriptedProcessor processor) = Topic(1);
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Fail("m-0-0", new InvalidOperationException("broken"));

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		Assert.Empty(kafka.Commits);
		Assert.Equal(2, kafka.Sources.Count);
	}

	// Offsets have gaps, after compaction for example, and a partition that is given out again starts over
	[Fact]
	public void Commit_OffsetsWithGapsAndAPartitionReadAgain_FollowWhatWasRead()
	{
		KafkaOffsets offsets = new();
		KafkaOffsets.Entry first = offsets.Add(0, 3);
		KafkaOffsets.Entry second = offsets.Add(0, 9);
		second.Settled = true;
		Assert.Empty(offsets.TakeCommittable());
		first.Settled = true;
		Assert.Equal((0, 10L), Assert.Single(offsets.TakeCommittable()));

		KafkaOffsets.Entry old = offsets.Add(0, 12);
		KafkaOffsets.Entry again = offsets.Add(0, 12);
		old.Settled = true;
		Assert.Empty(offsets.TakeCommittable());
		again.Settled = true;
		Assert.Equal((0, 13L), Assert.Single(offsets.TakeCommittable()));
	}

	private static (FakeKafka Kafka, ScriptedProcessor Processor) Topic(int records)
	{
		FakeKafka kafka = new();
		for (int index = 0; index < records; index++)
		{
			kafka.Add();
		}

		return (kafka, new ScriptedProcessor());
	}

	// Time for the consumer to have acted on what was settled
	private static Task PollsAsync(FakeKafka kafka)
	{
		int polls = kafka.Polls;
		return KafkaConsumerHost.UntilAsync(() => kafka.Polls > polls + 5);
	}
}
