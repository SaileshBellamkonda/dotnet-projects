// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Exceptions;

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// What an operator sees of the processor. The expectations come from the rules of the trigger contract: a counter of the
/// settled outcomes and one of the repeated dispatches, on the meter of the step libraries, and log entries that name the
/// subscription, the message id, a reason or an exception type, and nothing else of a message.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class ProcessorReportingTests
{
	[Fact]
	public async Task Process_CountsEverySettledOutcome()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.Filter = "body.orderId != 'skip'");

		await host.ProcessAsync(TriggerTestHost.Message());
		await host.ProcessAsync(TriggerTestHost.Message());
		await host.ProcessAsync(TriggerTestHost.Message("""{"orderId":"skip"}"""));
		await host.ProcessAsync(TriggerTestHost.Message("no json"));

		Assert.Equal(
			[
				"subscription=orders,outcome=accepted",
				"subscription=orders,outcome=duplicate",
				"subscription=orders,outcome=filtered",
				"subscription=orders,outcome=rejected",
			],
			host.Metrics.Of("goldbull.workflow.triggers"));
		Assert.Empty(host.Metrics.Of("goldbull.workflow.triggers.retries"));
		Assert.Equal(["GoldBull.Workflow.Infrastructure"], host.Metrics.Meters);
	}

	[Fact]
	public async Task Process_CountsEveryRepeatedDispatchByItsCause()
	{
		Queue<Exception> errors = new(
		[
			new TransientWorkflowStoreException("Away."),
			new TransientWorkflowStoreException("Away."),
			new InvalidOperationException("Broken."),
		]);
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(clientFault: (method, _) =>
			method.Name == nameof(IWorkflowClient.StartWorkflowAsync) && errors.TryDequeue(out Exception? error) ? error : null);

		await host.ProcessAsync(TriggerTestHost.Message());

		Assert.Equal(
			[
				"subscription=orders,cause=unavailable",
				"subscription=orders,cause=unavailable",
				"subscription=orders,cause=failed",
			],
			host.Metrics.Of("goldbull.workflow.triggers.retries"));
		Assert.Equal(["subscription=orders,outcome=accepted"], host.Metrics.Of("goldbull.workflow.triggers"));
	}

	/// <summary>A message id comes from the publisher, so it must not be able to begin a log line of its own.</summary>
	[Fact]
	public async Task Process_ForARejectedMessage_LogsTheReasonAndNothingOfTheMessage()
	{
		using LogRecorder logs = new();
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options => options.HeaderAllowList.Add("x-token"),
			logs: logs);

		await host.ProcessAsync(TriggerTestHost.Message("SECRET-BODY", "m-1\r\nforged", new() { ["x-token"] = "SECRET-HEADER" }));

		(string text, bool hasException) = Assert.Single(logs.Entries);
		Assert.Contains("'orders'", text, StringComparison.Ordinal);
		Assert.Contains("'m-1 forged'", text, StringComparison.Ordinal);
		Assert.Contains("invalid-body", text, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
		Assert.False(hasException);
	}

	[Fact]
	public async Task Process_LogsTheTypeOfTheErrorBehindAHeldMessage_AndNotItsText()
	{
		using LogRecorder logs = new();
		Queue<Exception> errors = new(
		[
			new TransientWorkflowStoreException("SECRET-STORE"),
			new InvalidOperationException("SECRET-DETAIL"),
		]);
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			clientFault: (method, _) =>
				method.Name == nameof(IWorkflowClient.StartWorkflowAsync) && errors.TryDequeue(out Exception? error) ? error : null,
			logs: logs);

		await host.ProcessAsync(TriggerTestHost.Message("""{"orderId":"SECRET-BODY"}"""));

		string all = string.Join('\n', logs.Entries.Select(static entry => entry.Text));
		Assert.Contains("TransientWorkflowStoreException", all, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", all, StringComparison.Ordinal);
		Assert.Contains("holds message 'm-1'", all, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRET", all, StringComparison.Ordinal);
		Assert.All(logs.Entries, static entry => Assert.False(entry.HasException));
	}
}
