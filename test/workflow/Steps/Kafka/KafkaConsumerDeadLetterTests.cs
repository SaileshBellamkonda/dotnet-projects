// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text;

using Confluent.Kafka;

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>
/// What becomes of a rejected record: written to the dead letter topic and then committed, or, without one, its partition stops. It is never
/// passed over.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaConsumerDeadLetterTests
{
	[Fact]
	public async Task Consumer_RejectedRecord_IsWrittenAsItIsWithItsReasonAndThenCommitted()
	{
		FakeKafka kafka = new();
		kafka.Add("not json", key: "order-1", headers: new() { ["goldbull-message-id"] = "id-1", ["tenant"] = "a" });
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.DeadLetterTopic = "orders.dead", kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Settle("id-1", WorkflowTriggerOutcome.Rejected);

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 1).ConfigureAwait(true);
		(string topic, KafkaRecord record) = Assert.Single(kafka.Forwarded);
		Assert.Equal("orders.dead", topic);
		Assert.Equal(("order-1", "not json"), (Encoding.UTF8.GetString(record.Key!), Encoding.UTF8.GetString(record.Value!)));
		Assert.Equal(
			[("goldbull-message-id", "id-1"), ("tenant", "a"), ("goldbull-dead-letter-reason", "invalid-body")],
			record.Headers.Select(static header => (header.Name, Encoding.UTF8.GetString(header.Value!))));
	}

	// The write is confirmed before the commit: one that fails leaves the record to be read again
	[Fact]
	public async Task Consumer_DeadLetterThatCannotBeWritten_IsNotCommittedAndTriedAgain()
	{
		FakeKafka kafka = new() { ForwardFailure = new InvalidOperationException($"refused '{KafkaStepsHost.PASSWORD}'") };
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.DeadLetterTopic = "orders.dead", kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		Assert.Empty(kafka.Commits);
		Assert.Contains("refused", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, host.Log.Text, StringComparison.Ordinal);

		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 1).ConfigureAwait(true);
		Assert.Single(kafka.Forwarded);
	}

	// Writing it again cannot work, so it is treated as if there were no dead letter topic. The log says why and nothing of the record
	[Theory]
	[InlineData(ErrorCode.MsgSizeTooLarge)]
	[InlineData(ErrorCode.RecordListTooLarge)]
	[InlineData(ErrorCode.InvalidRecord)]
	[InlineData(ErrorCode.PolicyViolation)]
	[InlineData(ErrorCode.TopicException)]
	[InlineData(ErrorCode.TopicAuthorizationFailed)]
	public async Task Consumer_DeadLetterThatTheTopicRefusesForGood_StopsItsPartition(ErrorCode code)
	{
		FakeKafka kafka = new() { ForwardFailure = new KafkaException(new Error(code)) };
		kafka.Add("record-content", key: "record-key");
		ScriptedProcessor processor = new();
		using StoppedCounter stopped = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.DeadLetterTopic = "orders.dead", kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);

		await KafkaConsumerHost.UntilAsync(() => kafka.Stopped.Contains(0)).ConfigureAwait(true);
		await PollsAsync(kafka).ConfigureAwait(true);
		Assert.Single(processor.Received);
		Assert.Single(kafka.Sources);
		Assert.Empty(kafka.Commits);
		Assert.Contains("stopped partition 0", host.Log.Text, StringComparison.Ordinal);
		Assert.Contains(code.ToString(), host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("record-content", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("record-key", host.Log.Text, StringComparison.Ordinal);
		Assert.True(stopped.Count >= 1);
	}

	[Theory]
	[InlineData(ErrorCode.Local_MsgTimedOut)]
	[InlineData(ErrorCode.Local_Transport)]
	[InlineData(ErrorCode.NotEnoughReplicas)]
	[InlineData(ErrorCode.UnknownTopicOrPart)]
	public async Task Consumer_DeadLetterThatFailsForNow_IsTriedAgain(ErrorCode code)
	{
		FakeKafka kafka = new() { ForwardFailure = new KafkaException(new Error(code)) };
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.DeadLetterTopic = "orders.dead", kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 1).ConfigureAwait(true);
		Assert.Empty(kafka.Stopped);
	}

	[Fact]
	public async Task Consumer_RejectedRecordWithoutADeadLetterTopic_StopsItsPartitionOnly()
	{
		FakeKafka kafka = new();
		kafka.Add();
		ScriptedProcessor processor = new();
		using StoppedCounter stopped = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);

		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);
		await KafkaConsumerHost.UntilAsync(() => kafka.Stopped.Contains(0)).ConfigureAwait(true);
		kafka.Add();
		kafka.Add(partition: 1);

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		processor.Settle("m-1-0");
		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(1) == 1).ConfigureAwait(true);
		Assert.Equal(["m-0-0", "m-1-0"], processor.Received.Select(static message => message.MessageId!));
		Assert.False(kafka.Committed.ContainsKey(0));
		Assert.Empty(kafka.Forwarded);
		Assert.Contains("stopped partition 0", host.Log.Text, StringComparison.Ordinal);
		Assert.True(stopped.Count >= 1);
	}

	// A record of a stopped partition that is given out all the same is not dispatched
	[Fact]
	public async Task Consumer_RecordOfAStoppedPartition_IsNotDispatched()
	{
		FakeKafka kafka = new();
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);
		processor.Settle("m-0-0", WorkflowTriggerOutcome.Rejected);
		await KafkaConsumerHost.UntilAsync(() => kafka.Stopped.Contains(0)).ConfigureAwait(true);

		kafka.IgnoresPause = true;
		kafka.Add();
		await PollsAsync(kafka).ConfigureAwait(true);

		Assert.Single(processor.Received);
	}

	// The metric of this consumer, whatever else in the process counts on the same meter
	private sealed class StoppedCounter : IDisposable
	{
		private readonly MeterListener _listener = new();
		private int _count;

		public StoppedCounter()
		{
			_listener.InstrumentPublished = static (instrument, listener) =>
			{
				if (instrument.Name == "step.kafka.stopped_partitions")
				{
					listener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _count, (int)value));
			_listener.Start();
		}

		public int Count => Volatile.Read(ref _count);

		public void Dispose() => _listener.Dispose();
	}

	private static Task PollsAsync(FakeKafka kafka)
	{
		int polls = kafka.Polls;
		return KafkaConsumerHost.UntilAsync(() => kafka.Polls > polls + 5);
	}
}
