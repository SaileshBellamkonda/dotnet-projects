// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The consumer over a stand in for the client: what it subscribes to, what a record becomes and how it keeps its membership.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaConsumerTests
{
	[Fact]
	public async Task Consumer_SubscribesToItsTopicAsItsGroupFromTheStart()
	{
		FakeKafka kafka = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => kafka.Polls > 0).ConfigureAwait(true);

		Assert.Equal(("orders.in", "workflow", AutoOffsetReset.Earliest), (kafka.Sources[0].Topic, kafka.Sources[0].GroupId, kafka.Sources[0].AutoOffsetReset));
	}

	[Fact]
	public async Task Consumer_RecordWithItsMessageId_BecomesTheMessage()
	{
		FakeKafka kafka = new();
		kafka.Add("{\"id\":1}", key: "order-1", headers: new() { ["goldbull-message-id"] = "id-1", ["content-type"] = "application/json", ["tenant"] = "a" });
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		Assert.True(processor.Received.TryPeek(out WorkflowTriggerMessage? message));
		Assert.Equal(("id-1", "order-1", "application/json"), (message.MessageId, message.Subject, message.ContentType));
		Assert.Equal("{\"id\":1}"u8.ToArray(), message.Body.ToArray());
		Assert.Equal("a", message.Headers["tenant"]);
	}

	// A record from a producer that sets no id is told apart by where it is, in this topic and not in a later one of the same name
	[Theory]
	[InlineData(null)]
	[InlineData(" ")]
	public async Task Consumer_RecordWithoutAMessageId_IsNamedByItsPlace(string? id)
	{
		FakeKafka kafka = new();
		kafka.Add(partition: 2, headers: id is null ? [] : new() { ["goldbull-message-id"] = id });
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		Assert.True(processor.Received.TryPeek(out WorkflowTriggerMessage? message));
		Assert.Equal("topic-id:orders.in-2-0", message.MessageId);
	}

	// The client counts a member that stops polling as gone, so polling goes on while nothing more can be taken
	[Fact]
	public async Task Consumer_AtMaxConcurrency_TakesNoMoreAndKeepsPolling()
	{
		FakeKafka kafka = new();
		for (int index = 0; index < 5; index++)
		{
			kafka.Add();
		}

		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.Trigger.MaxConcurrency = 2, kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2 && kafka.Paused).ConfigureAwait(true);
		int polls = kafka.Polls;
		await KafkaConsumerHost.UntilAsync(() => kafka.Polls > polls + 5).ConfigureAwait(true);
		Assert.Equal(2, processor.Received.Count);

		for (int index = 0; index < 5; index++)
		{
			await KafkaConsumerHost.UntilAsync(() => processor.Received.Count > index).ConfigureAwait(true);
			processor.Settle($"m-0-{index}");
		}

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 5).ConfigureAwait(true);
		Assert.Equal(5, processor.Received.Count);
	}

	// A partition assigned after the pause gives out records until the next pause; they are read again, not dropped
	[Fact]
	public async Task Consumer_RecordGivenOutAtMaxConcurrency_IsTakenLater()
	{
		FakeKafka kafka = new() { IgnoresPause = true };
		kafka.Add();
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.Trigger.MaxConcurrency = 1, kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);
		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 1).ConfigureAwait(true);
		int polls = kafka.Polls;
		await KafkaConsumerHost.UntilAsync(() => kafka.Polls > polls + 5).ConfigureAwait(true);
		Assert.Single(processor.Received);

		processor.Settle("m-0-0");

		await KafkaConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		processor.Settle("m-0-1");
		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 2).ConfigureAwait(true);
	}

	// One record at a time over a poll that waits its whole timeout: waiting out each poll would take ten seconds for a hundred records
	[Fact]
	public async Task Consumer_FullAgainAndAgain_TakesTheNextRecordAsSoonAsOneFinishes()
	{
		FakeKafka kafka = new();
		for (int index = 0; index < 100; index++)
		{
			kafka.Add();
		}

		RecordingProcessor processor = new();
		System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			static options => options.Trigger.MaxConcurrency = 1, kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => kafka.Committed.GetValueOrDefault(0) == 100).ConfigureAwait(true);

		Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(5), $"100 records took {elapsed.Elapsed}.");
	}

	// The consumer asks for the connection as the step Kafka/Consume
	[Theory]
	[InlineData("Kafka/Consume", true)]
	[InlineData("Kafka/Produce", false)]
	public async Task Consumer_ConnectionRestrictedToSteps_ConnectsOnlyWhenItsNameIsListed(string allowed, bool connects)
	{
		Dictionary<string, string?> settings = KafkaStepsHost.Connection();
		settings[$"Connections:{KafkaStepsHost.NAME}:AllowedSteps:0"] = allowed;
		FakeKafka kafka = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(settings: settings, kafka: kafka).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => kafka.Polls > 0 || host.Log.Text.Length > 0).ConfigureAwait(true);

		Assert.Equal(connects, kafka.Connections.Count > 0);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Consumer_PlaintextConnection_NeedsTheConsentOfTheHost(bool allowed)
	{
		FakeKafka kafka = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(
			settings: KafkaStepsHost.Plaintext("broker:9092"), kafka: kafka, allowPlaintext: allowed).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => kafka.Polls > 0 || host.Log.Text.Length > 0).ConfigureAwait(true);

		Assert.Equal(allowed, kafka.Connections.Count > 0);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Consumer_SecretRepeatedByTheClient_IsNotInTheLog(bool atSubscribe)
	{
		KafkaException failure = new(new Error(ErrorCode.Local_Authentication, $"refused '{KafkaStepsHost.PASSWORD}'"));
		FakeKafka kafka = atSubscribe ? new() { SubscribeFailure = failure } : new() { Error = failure };
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => host.Log.Text.Contains("refused", StringComparison.Ordinal)).ConfigureAwait(true);

		Assert.DoesNotContain(KafkaStepsHost.PASSWORD, host.Log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(ErrorCode.Local_Fatal, true, 2)]
	[InlineData(ErrorCode.UnknownTopicOrPart, false, 1)]
	public async Task Consumer_FailedPoll_SubscribesAgainOnlyWhenTheClientCannotGoOn(ErrorCode code, bool fatal, int subscriptions)
	{
		FakeKafka kafka = new() { ConsumeFailure = new KafkaException(new Error(code, "reason", fatal)) };
		kafka.Add();
		ScriptedProcessor processor = new();
		KafkaConsumerHost host = await KafkaConsumerHost.StartAsync(kafka: kafka, processor: processor).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable hostDisposal = host.ConfigureAwait(true);

		await KafkaConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		Assert.Equal(subscriptions, kafka.Sources.Count);
	}
}
