// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow;
using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Engine.Command;
using GoldBull.Workflow.History;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Plants recognisable phone numbers, addresses and URLs everywhere a host keeps or writes them, runs escalations and every
/// send step, and searches all that workflow history and the alert history recorded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HistoryPrivacyTests
{
	private static readonly Guid Repair = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
	private static readonly Guid BrokenRepair = Guid.Parse("00000000-0000-0000-0000-0000000000d2");

	private static readonly AlertActor Actor = new() { UserId = PrivacyHost.UserId, Name = PrivacySeeds.ACTOR };

	// The alert is reported, runs to its end unanswered, is reported again, reassigned, acknowledged and resolved.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Escalation_OverEveryChannel_RecordsNoSeededValue_AndReplays(bool providersFail)
	{
		PrivacyHost host = await PrivacyHost.StartAsync(providersFail, Rules());
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		AlertOpenRequest report = new()
		{
			AssignmentGroupId = PrivacyHost.GroupId,
			DedupKey = "disk-full",
			Data = new JsonObject { ["contact"] = PrivacySeeds.EMAIL, ["details"] = PrivacySeeds.ALL },
		};

		Alert alert = (await host.Service.OpenAsync(report, host.Token)).Alert;
		Assert.True(await host.Service.LinkTicketAsync(alert.Id, PrivacySeeds.ALL, Actor, host.Token));
		List<string> recorded = [];
		IReadOnlyList<string> first = await host.CompleteAsync(EscalationNames.InstanceId(alert.Id, 1));
		recorded.AddRange(first);

		_ = await host.Service.OpenAsync(report, host.Token);
		Assert.True(await host.Service.ReassignAsync(alert.Id, PrivacyHost.FallbackId, Actor, host.Token));
		string third = EscalationNames.InstanceId(alert.Id, 3);
		await host.ElapseUntilAsync(
			async () => (await host.HistoryAsync(third).ConfigureAwait(true)).Any(entry => entry.Contains("OpsRotaPlus/NotifyRecipient", StringComparison.Ordinal)),
			"a page of the third run");
		_ = await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		IReadOnlyList<string> last = await host.CompleteAsync(third);
		_ = await host.Service.ResolveAsync(alert.Id, Actor, host.Token);
		recorded.AddRange(last);
		recorded.AddRange(await host.HistoryAsync(EscalationNames.InstanceId(alert.Id, 2)));
		recorded.AddRange(await host.CompleteAsync(EscalationNames.AutomationInstanceId(alert.Id, Repair)));
		recorded.AddRange(await host.CompleteAsync(EscalationNames.AutomationInstanceId(alert.Id, BrokenRepair)));

		AssertNoSeededValue(recorded);
		AssertNoSeededValue([.. host.Alerts.Events.Select(entry => JsonSerializer.Serialize(entry))]);

		// The search above means nothing unless the run did what it was set up to do.
		Assert.Contains(recorded, entry => entry.Contains("[email]", StringComparison.Ordinal));
		AlertEventKind[] kinds = [.. host.Alerts.Events.Select(entry => entry.Kind)];
		Assert.Contains(AlertEventKind.AutomationStarted, kinds);
		Assert.Contains(AlertEventKind.ConditionInvalid, kinds);
		Assert.Contains(AlertEventKind.Acknowledged, kinds);

		if (providersFail)
		{
			Assert.Empty(host.Providers.Sent);
			Assert.Contains(AlertEventKind.NotificationFailed, kinds);
			Assert.Contains(recorded, entry => entry.Contains("failed (InvalidOperationException)", StringComparison.Ordinal));
		}
		else
		{
			Assert.Equal(7, host.Providers.Sent.Select(sent => sent.Channel).Distinct().Count() + (host.Connections.Posted.IsEmpty ? 0 : 1));
			Assert.Contains(AlertEventKind.DeliveryFailed, kinds);
		}

		AssertReplays(first);
		AssertReplays(last);
	}

	// Acknowledged, reminded, reopened at the deadline, acknowledged and resolved. The source answers in one case and only
	// throws in the other, where every send fails too.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DeadlineWatch_RecordsNoSeededValue_AndReplays(bool fails)
	{
		SeededSource source = new(fails);
		PrivacyHost host = await PrivacyHost.StartAsync(fails, [], resolveMinutes: 100, source);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		AlertOpenRequest report = new()
		{
			AssignmentGroupId = PrivacyHost.GroupId,
			DedupKey = "disk-full",
			Data = new JsonObject { ["contact"] = PrivacySeeds.EMAIL, ["details"] = PrivacySeeds.ALL },
			TicketReference = PrivacySeeds.ALL,
		};
		Alert alert = (await host.Service.OpenAsync(report, host.Token)).Alert;
		source.Opened = alert.OpenedAt;
		string instance = EscalationNames.InstanceId(alert.Id, 1);
		await host.ElapseUntilAsync(
			async () => (await host.HistoryAsync(instance).ConfigureAwait(true)).Any(entry => entry.Contains("OpsRotaPlus/NotifyRecipient", StringComparison.Ordinal)),
			"a page");

		_ = await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await host.ElapseUntilAsync(
			() => Task.FromResult(host.Alerts.Events.Any(entry => entry.Kind == AlertEventKind.DeadlinePassed)),
			"the deadline");
		_ = await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		_ = await host.Service.RefreshDeadlineAsync(alert.Id, host.Token);
		_ = await host.Service.ResolveAsync(alert.Id, Actor, host.Token);
		IReadOnlyList<string> history = await host.CompleteAsync(instance);

		AssertNoSeededValue(history);
		AssertNoSeededValue([.. host.Alerts.Events.Select(entry => JsonSerializer.Serialize(entry))]);
		AssertReplays(history);

		// The search above means nothing unless the run did what it was set up to do.
		foreach (string step in new[] { "OpsRotaPlus/EvaluateDeadline", "OpsRotaPlus/RemindAcknowledger", "OpsRotaPlus/ReopenForDeadline" })
		{
			Assert.Contains(history, entry => entry.Contains(step, StringComparison.Ordinal));
		}

		Assert.Contains(host.Alerts.Events, entry => fails
			? entry is { Kind: AlertEventKind.NotificationFailed, Detail: "Deadline reminder" }
			: entry.Kind == AlertEventKind.DeadlineReminder);
		Assert.Contains(host.Alerts.Events, entry => entry.Kind == AlertEventKind.DeadlineChanged);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendSteps_ThroughTheTypedClient_RecordNoSeededValue(bool providersFail)
	{
		PrivacyHost host = await PrivacyHost.StartAsync(providersFail, []);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.StartWorkflowAsync(SendEverythingWorkflow.NAME, "send-everything");

		IReadOnlyList<string> history = await host.CompleteAsync("send-everything");

		AssertNoSeededValue(history);
		Assert.Contains(history, entry => entry.Contains(PrivacySeeds.MASKED_TEXT, StringComparison.Ordinal));
		SendEverythingResult result = (SendEverythingResult)JsonPayloadSerializer.Default.Deserialize(
			Completion(history).Result, typeof(SendEverythingResult))!;
		Assert.Equal(SendEverythingWorkflow.SENDS, result.Answers.Count);

		if (providersFail)
		{
			Assert.All(result.Answers, answer => Assert.Contains("failed", answer, StringComparison.Ordinal));
		}
		else
		{
			Assert.All(host.Providers.Sent, sent => Assert.Contains(PrivacySeeds.MASKED_TEXT, sent.Text, StringComparison.Ordinal));
			Assert.Equal(3, host.Connections.Posted.Count);
		}
	}

	// Documented gap: without the typed client nothing runs before the engine records the input.
	[Fact]
	public async Task SendStep_CalledByNameWithAPlainString_IsRecordedAsGiven_AndSendsItMasked()
	{
		PrivacyHost host = await PrivacyHost.StartAsync(providersFail: false, []);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.StartWorkflowAsync(SendByNameWorkflow.NAME, "send-by-name");

		IReadOnlyList<string> history = await host.CompleteAsync("send-by-name");

		Assert.Contains(history, entry => entry.Contains("caller@zzseed.example", StringComparison.Ordinal));
		Assert.StartsWith(PrivacySeeds.MASKED_TEXT, Assert.Single(host.Providers.Sent).Text, StringComparison.Ordinal);
	}

	// Documented gap: what an automation workflow returns or throws is written to the history of the escalation as it is.
	[Fact]
	public async Task AutomationResult_IsRecordedAsGivenInTheHistoryOfTheRun()
	{
		PrivacyHost host = await PrivacyHost.StartAsync(providersFail: false, [Rule(Repair, LeakyRepairWorkflow.NAME, null)]);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		AlertOpenRequest report = new()
		{
			AssignmentGroupId = PrivacyHost.GroupId,
			DedupKey = "disk-full",
			Data = new JsonObject { ["contact"] = PrivacySeeds.EMAIL },
		};

		Alert alert = (await host.Service.OpenAsync(report, host.Token)).Alert;
		IReadOnlyList<string> history = await host.CompleteAsync(EscalationNames.InstanceId(alert.Id, 1));

		Assert.Contains(history, entry => entry.Contains(PrivacySeeds.EMAIL, StringComparison.Ordinal));
	}

	// A ticket system whose errors are as seeded as its ticket references.
	private sealed class SeededSource(bool fails) : IOpsRotaPlusAlertDeadlineSource
	{
		public DateTime Opened { get; set; }

		public Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
			=> fails
				? throw PrivacySeeds.Failure()
				: Task.FromResult<AlertTicketDeadline?>(new AlertTicketDeadline { ResolveBy = Opened.AddMinutes(100) });
	}

	private static void AssertNoSeededValue(IReadOnlyList<string> recorded)
	{
		Assert.NotEmpty(recorded);
		Assert.All(recorded, entry => Assert.All(PrivacySeeds.Markers, marker => Assert.DoesNotContain(marker, entry, StringComparison.OrdinalIgnoreCase)));
	}

	private static ExecutionCompletedRecord Completion(IReadOnlyList<string> history)
		=> Assert.Single(Events(history).OfType<ExecutionCompletedRecord>());

	private static IReadOnlyList<WorkflowEvent> Events(IReadOnlyList<string> history)
		=> [.. history.Select(entry => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(entry, typeof(WorkflowEvent))!)];

	// Runs the workflow again over what it recorded. A step or timer out of order fails the replay.
	private static void AssertReplays(IReadOnlyList<string> history)
	{
		EscalationWorkflow workflow = new(Options.Create(new OpsRotaPlusStepsOptions()), NullLogger<EscalationWorkflow>.Instance);

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(new WorkflowReplayState(Events(history)), workflow).Execute();

		CompleteWorkflowAction completed = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal((WorkflowStatus.Completed, Completion(history).Result), (completed.Status, completed.Result));
	}

	// Rule input is masked by the matching step; the other rules hold seeded values where nothing is started.
	private static AutomationRule[] Rules()
	{
		JsonObject input = new()
		{
			["note"] = PrivacySeeds.TEXT,
			["people"] = new JsonArray("caller@zzseed.example", new JsonObject { ["+44 7700 900456"] = "desk" }),
		};

		return
		[
			Rule(Repair, RepairWorkflow.NAME, input),
			Rule(BrokenRepair, BrokenRepairWorkflow.NAME, input.DeepClone()),
			Rule(Guid.CreateVersion7(), PrivacySeeds.URL, input.DeepClone()),
			Rule(Guid.CreateVersion7(), RepairWorkflow.NAME, null) with { Tool = AutomationTool.Ansible, ToolConfig = new JsonObject { ["job_template"] = PrivacySeeds.ALL } },
			Rule(Guid.CreateVersion7(), RepairWorkflow.NAME, null) with { Conditions = new JsonObject { ["no_such_operator"] = new JsonArray(PrivacySeeds.ALL) } },
		];
	}

	private static AutomationRule Rule(Guid id, string workflow, JsonNode? input)
	{
		JsonObject config = new() { ["workflow_name"] = workflow, ["workflow_version"] = "V1" };

		if (input is not null)
		{
			config["workflow_input"] = input;
		}

		return new AutomationRule
		{
			Id = id,
			Conditions = new JsonObject { ["=="] = new JsonArray(new JsonObject { ["var"] = "contact" }, PrivacySeeds.EMAIL) },
			Tool = AutomationTool.Workflow,
			ToolConfig = config,
			Order = 1,
			Metadata = new JsonObject(),
			IsActive = true,
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		};
	}
}
