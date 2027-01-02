// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>
/// What the consumer takes, keeps and deletes. The client seam stands in for the service, so that the calls can be counted and time can be moved.
/// </summary>
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsConsumerTests
{
	// A consumer of a connection restricted to other steps does not use it
	[Theory]
	[InlineData("Sqs/Consume", true)]
	[InlineData("Sqs/Send", false)]
	public async Task Consumer_RestrictedConnection_IsUsedOnlyWhenItListsTheConsumer(string allowedStep, bool used)
	{
		Dictionary<string, string?> settings = SqsStepsHost.Connection();
		settings[$"Connections:{SqsStepsHost.NAME}:AllowedSteps:0"] = allowedStep;
		FakeSqs sqs = new();

		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(settings: settings, sqs: sqs).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !sqs.Asked.IsEmpty || host.Log.Text.Contains("failed", StringComparison.Ordinal)).ConfigureAwait(true);

		Assert.Equal(used, sqs.Connections.Count > 0);
	}

	[Fact]
	public async Task Consumer_Receive_AsksForTheFreeSlotsAndAtMostTen()
	{
		FakeSqs sqs = new();
		for (int index = 0; index < 13; index++)
		{
			sqs.Add($"id-{index}");
		}

		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(
			static options => options.Trigger.MaxConcurrency = 12, sqs: sqs, processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => processor.Received.Count == 12).ConfigureAwait(true);

		// Every slot is taken: nothing is received until one is free
		Assert.Equal([10, 2], sqs.Asked);
		processor.Settle("id-0");
		await SqsConsumerHost.UntilAsync(() => processor.Received.Count == 13).ConfigureAwait(true);

		Assert.Equal([10, 2, 1], sqs.Asked.Take(3));
	}

	[Fact]
	public async Task Consumer_Holding_ReceivesNothingFurther()
	{
		FakeSqs sqs = new();
		ScriptedProcessor processor = new() { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Empty(sqs.Asked);
		processor.Hold.SetResult();

		await SqsConsumerHost.UntilAsync(() => !sqs.Asked.IsEmpty).ConfigureAwait(true);
	}

	// A rejected message is deleted once it is in the dead letter queue
	[Theory]
	[InlineData(WorkflowTriggerOutcome.Accepted, true)]
	[InlineData(WorkflowTriggerOutcome.Duplicate, true)]
	[InlineData(WorkflowTriggerOutcome.Filtered, true)]
	[InlineData(WorkflowTriggerOutcome.Rejected, true)]
	public async Task Consumer_SettledMessage_IsDeleted(WorkflowTriggerOutcome outcome, bool deleted)
	{
		FakeSqs sqs = new();
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);
		Assert.Empty(sqs.Deleted);

		processor.Settle("id-1", outcome);
		sqs.Add("id-last");
		await SqsConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		processor.Settle("id-last");
		await SqsConsumerHost.UntilAsync(() => sqs.Deleted.Contains("handle-id-last")).ConfigureAwait(true);

		Assert.Equal(deleted, sqs.Deleted.Contains("handle-id-1"));
		Assert.Equal(outcome == WorkflowTriggerOutcome.Rejected, sqs.DeadLetters.Contains(("https://sqs.example.test/orders-dead", "handle-id-1", "invalid-body")));
	}

	// The queue refuses every time: the message is kept, and there is one try for each time the service gives it out
	[Fact]
	public async Task Consumer_DeadLetterRefused_KeepsTheMessageAndTriesOnceForEachReceive()
	{
		FakeSqs sqs = new() { DeadLetterFailure = new InvalidOperationException($"Refused with {SqsStepsHost.SECRET_KEY}") };
		sqs.Add("id-1", "{\"secret\":\"zq9-body\"}");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);
		processor.Settle("id-1", WorkflowTriggerOutcome.Rejected);
		await SqsConsumerHost.UntilAsync(() => host.Log.Text.Contains("could not send", StringComparison.Ordinal)).ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(sqs.DeadLetterTries);
		sqs.Add("id-1");
		await SqsConsumerHost.UntilAsync(() => processor.Received.Count == 2).ConfigureAwait(true);
		processor.Settle("id-1", WorkflowTriggerOutcome.Rejected);
		await SqsConsumerHost.UntilAsync(() => sqs.DeadLetterTries.Count == 2).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		Assert.Empty(sqs.Deleted);
		Assert.DoesNotContain("zq9-body", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_DispatchThatThrows_KeepsTheMessageAndLogsNoBody()
	{
		FakeSqs sqs = new();
		sqs.Add("id-1", "{\"secret\":\"zq9-body\"}");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		processor.Fail("id-1", new InvalidOperationException($"Refused with {SqsStepsHost.SECRET_KEY}"));
		await SqsConsumerHost.UntilAsync(() => host.Log.Text.Contains("Refused with", StringComparison.Ordinal)).ConfigureAwait(true);

		Assert.Empty(sqs.Deleted);
		Assert.DoesNotContain("zq9-body", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, host.Log.Text, StringComparison.Ordinal);
	}

	// The visibility is extended at half of its time for as long as the dispatch takes, and no longer
	[Fact]
	public async Task Consumer_LongDispatch_ExtendsTheVisibilityUntilItIsSettled()
	{
		ManualTimeProvider time = new();
		FakeSqs sqs = new();
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor, time: time).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		for (int extension = 1; extension <= 3; extension++)
		{
			await SqsConsumerHost.UntilAsync(() => time.PendingTimers > 0).ConfigureAwait(true);
			time.Advance(TimeSpan.FromSeconds(30));
			await SqsConsumerHost.UntilAsync(() => sqs.Extensions.Count == extension).ConfigureAwait(true);
		}

		processor.Settle("id-1");
		await SqsConsumerHost.UntilAsync(() => !sqs.Deleted.IsEmpty).ConfigureAwait(true);
		time.Advance(TimeSpan.FromMinutes(5));

		Assert.Equal(Enumerable.Repeat(("handle-id-1", TimeSpan.FromSeconds(60)), 3), sqs.Extensions);
	}

	// The service allows 12 hours from the receive: the last extension ends there, and there is none after it
	[Fact]
	public async Task Consumer_DispatchOfTwelveHours_StopsExtendingAndLogs()
	{
		ManualTimeProvider time = new();
		FakeSqs sqs = new();
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(
			static options => options.VisibilityTimeout = TimeSpan.FromHours(5), sqs: sqs, processor: processor, time: time).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		for (int extension = 1; extension <= 3; extension++)
		{
			await SqsConsumerHost.UntilAsync(() => time.PendingTimers > 0).ConfigureAwait(true);
			time.Advance(TimeSpan.FromHours(2.5));
			await SqsConsumerHost.UntilAsync(() => sqs.Extensions.Count == extension).ConfigureAwait(true);
		}

		await SqsConsumerHost.UntilAsync(() => host.Log.Text.Contains("12 hours", StringComparison.Ordinal)).ConfigureAwait(true);

		// At 2.5 h and 5 h the whole 5 h fit; at 7.5 h only 4.5 h are left
		Assert.Equal([5d, 5d, 4.5d], sqs.Extensions.Select(static extended => extended.Visibility.TotalHours));
		Assert.Equal(0, time.PendingTimers);
	}

	[Fact]
	public async Task Consumer_ExtensionThatFails_IsTriedAgain()
	{
		ManualTimeProvider time = new();
		FakeSqs sqs = new() { ExtensionFailure = new HttpRequestException(HttpRequestError.ConnectionError) };
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor, time: time).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		for (int extension = 1; extension <= 2; extension++)
		{
			await SqsConsumerHost.UntilAsync(() => time.PendingTimers > 0).ConfigureAwait(true);
			time.Advance(TimeSpan.FromSeconds(30));
			await SqsConsumerHost.UntilAsync(() => sqs.Extensions.Count == extension).ConfigureAwait(true);
		}

		processor.Settle("id-1");
		await SqsConsumerHost.UntilAsync(() => !sqs.Deleted.IsEmpty).ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_ReceiveThatFails_IsTriedAgainWithoutTheKeyInTheLog()
	{
		FakeSqs sqs = new();
		sqs.ReceiveFailures.Enqueue(new InvalidOperationException($"Refused with {SqsStepsHost.SECRET_KEY}"));
		sqs.ReceiveFailures.Enqueue(new InvalidOperationException("Refused again"));
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);

		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		Assert.Contains("Refused with", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_StoppedDuringADispatch_DeletesNothing()
	{
		FakeSqs sqs = new();
		sqs.Add("id-1");
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await SqsConsumerHost.StartAsync(sqs: sqs, processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		await host.StopAsync().ConfigureAwait(true);

		Assert.Empty(sqs.Deleted);
	}
}
