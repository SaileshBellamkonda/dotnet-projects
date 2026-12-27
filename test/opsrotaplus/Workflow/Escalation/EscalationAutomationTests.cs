// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Tests which automation rules the matching step hands out, over fake data operations and a fake alert store that claims
/// rules as the store does, and how a run starts the workflows beside the escalation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationAutomationTests
{
	private const string Address = "jane@example.com";

	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly Guid Third = Guid.Parse("00000000-0000-0000-0000-000000000003");
	private static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);

	private readonly List<AutomationRule> _rules = [];
	private readonly Dictionary<Guid, int> _claims = [];
	private readonly List<AlertEvent> _events = [];
	private readonly OpsRotaPlusStepsOptions _options = new();
	private int _runNumber = EscalationHost.RunNumber;
	private bool _alertExists = true;

	public EscalationAutomationTests()
		=> _options.AllowedAutomationWorkflows.Add(RepairWorkflow.NAME);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Match_AnswersEveryMatchingRuleInOrder_WithItsInputMasked()
	{
		_rules.Add(Rule(Second, 2, """{"true": []}"""));
		_rules.Add(Rule(First, 1, """{"==": [{"var": "host"}, "db-1"]}""") with { ToolConfig = Config(RepairWorkflow.NAME, "V1", new JsonObject { ["notify"] = Address }) });
		_rules.Add(Rule(Third, 3, """{"==": [{"var": "host"}, "web-1"]}"""));
		_rules.Add(Rule(Guid.NewGuid(), 0, """{"true": []}""") with { IsActive = false });

		IReadOnlyList<AutomationMatchV1> matches = await MatchAsync();

		Assert.Equal([First, Second], matches.Select(match => match.RuleId));
		Assert.Equal((RepairWorkflow.NAME, "V1", """{"notify":"[email]"}"""), (matches[0].WorkflowName, matches[0].WorkflowVersion, matches[0].Input!.ToString()));
		Assert.Null(matches[1].Input);
		Assert.Empty(_events);
	}

	// A repair must not run twice because the escalation started again.
	[Fact]
	public async Task Match_ARuleRunsOnceForAnAlert_AlsoInALaterRun()
	{
		_rules.Add(Rule(First, 1, """{"true": []}"""));

		IReadOnlyList<AutomationMatchV1> first = await MatchAsync();
		IReadOnlyList<AutomationMatchV1> retried = await MatchAsync();
		_runNumber++;
		_rules.Add(Rule(Second, 2, """{"true": []}"""));
		IReadOnlyList<AutomationMatchV1> later = await MatchAsync(_runNumber);

		Assert.Equal(First, Assert.Single(first).RuleId);
		Assert.Equal(First, Assert.Single(retried).RuleId);
		Assert.Equal(Second, Assert.Single(later).RuleId);
	}

	[Theory]
	[InlineData("not allowed", AlertEventKind.AutomationNotAllowed)]
	[InlineData("name of another case", AlertEventKind.AutomationNotAllowed)]
	[InlineData("ansible", AlertEventKind.AutomationUnsupported)]
	[InlineData("version that is no text", AlertEventKind.AutomationFailed)]
	[InlineData("broken condition", AlertEventKind.ConditionInvalid)]
	public async Task Match_RuleThatCannotStart_IsRecordedAndLeftOut(string why, AlertEventKind kind)
	{
		AutomationRule rule = Rule(First, 1, """{"true": []}""");
		_rules.Add(why switch
		{
			"not allowed" => rule with { ToolConfig = Config("Test/Format", "V1") },
			"name of another case" => rule with { ToolConfig = Config("test/repair", "V1") },
			"ansible" => rule with { Tool = AutomationTool.Ansible, ToolConfig = new JsonObject { ["job_template_id"] = 7 } },
			"version that is no text" => rule with { ToolConfig = new JsonObject { ["workflow_name"] = RepairWorkflow.NAME, ["workflow_version"] = 2 } },
			_ => rule with { Conditions = JsonNode.Parse("""{"no_such_operator": []}""")! },
		});

		Assert.Empty(await MatchAsync());

		AlertEvent recorded = Assert.Single(_events);
		Assert.Equal((kind, $"Automation rule {First}"), (recorded.Kind, recorded.Detail));
	}

	[Fact]
	public async Task Match_EmptyAllowList_StartsNothing()
	{
		_options.AllowedAutomationWorkflows.Clear();
		_rules.Add(Rule(First, 1, """{"true": []}"""));

		Assert.Empty(await MatchAsync());
		Assert.Equal(AlertEventKind.AutomationNotAllowed, Assert.Single(_events).Kind);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Match_UnknownAlertOrNewerRun_ClaimsAndRecordsNothing(bool exists)
	{
		_alertExists = exists;
		_rules.Add(Rule(First, 1, """{"true": []}"""));

		Assert.Empty(await MatchAsync(EscalationHost.RunNumber - 1));
		Assert.Empty(_claims);
		Assert.Empty(_events);
	}

	[Fact]
	public async Task Run_StartsTheWorkflowsBesideTheEscalation_AndKeepsTheAddressOutOfBothHistories()
	{
		_rules.Add(Rule(First, 1, """{"true": []}""") with { ToolConfig = Config(RepairWorkflow.NAME, "V1", new JsonObject { ["notify"] = Address }) });
		FakeEscalationSteps steps = new() { Match = request => Steps().MatchAutomationRulesAsync(request, Token) };
		steps.AddLevel(1, Delay, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await host.ExpectLevelTimerAsync(1, Delay);
		await host.WaitForAsync(() => steps.Events.Any(entry => entry.Kind == AlertEventKind.AutomationStarted), "the automation");
		Assert.Empty(steps.Pages);
		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		IReadOnlyList<string> parent = await host.HistoryAsync();
		IReadOnlyList<string> child = await host.HistoryAsync(EscalationNames.AutomationInstanceId(FakeEscalationSteps.AlertId, First));
		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Contains(child, payload => payload.Contains("[email]", StringComparison.Ordinal));
		Assert.DoesNotContain(parent.Concat(child), payload => payload.Contains(Address, StringComparison.Ordinal));
		Assert.DoesNotContain(steps.Events, entry => entry.Kind == AlertEventKind.AutomationFailed);
	}

	[Theory]
	[InlineData(BrokenRepairWorkflow.NAME)]
	[InlineData("Test/NotRegistered")]
	public async Task Run_WorkflowThatFails_IsRecordedAndTheEscalationGoesOn(string name)
	{
		FakeEscalationSteps steps = new();
		steps.Automations.Add(new AutomationMatchV1(First, name, "V1", null));
		steps.Automations.Add(new AutomationMatchV1(Third, RepairWorkflow.NAME, "V1", null));
		steps.AddLevel(1, Delay, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Single(steps.Pages);
		Assert.Single(steps.FallbackPages);
		Assert.Equal($"Automation rule {First}", Assert.Single(steps.Events, entry => entry.Kind == AlertEventKind.AutomationFailed).Detail);
		Assert.Equal(2, steps.Events.Count(entry => entry.Kind == AlertEventKind.AutomationStarted));
	}

	// The level timer is armed although the rules could not be read yet.
	[Fact]
	public async Task Run_MatchingThatFails_DoesNotHoldBackThePages_AndIsRetried()
	{
		FakeEscalationSteps steps = new();
		steps.Failures["MatchAutomationRulesAsync"] = 3;
		steps.Automations.Add(new AutomationMatchV1(First, RepairWorkflow.NAME, "V1", null));
		steps.AddLevel(1, Delay, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await host.ExpectLevelTimerAsync(1, Delay);
		Assert.DoesNotContain(steps.Events, entry => entry.Kind == AlertEventKind.AutomationStarted);
		await host.ElapseToTheEndAsync();

		Assert.Single(steps.Events, entry => entry.Kind == AlertEventKind.AutomationStarted);
	}

	private static JsonObject Config(string name, string version, JsonNode? input = null)
	{
		JsonObject config = new() { ["workflow_name"] = name, ["workflow_version"] = version };

		if (input is not null)
		{
			config["workflow_input"] = input;
		}

		return config;
	}

	private static AutomationRule Rule(Guid id, int order, string conditions) => new()
	{
		Id = id,
		Order = order,
		Conditions = JsonNode.Parse(conditions)!,
		Tool = AutomationTool.Workflow,
		ToolConfig = Config(RepairWorkflow.NAME, "V1"),
		Metadata = new JsonObject(),
		IsActive = true,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};

	private Task<IReadOnlyList<AutomationMatchV1>> MatchAsync(int runNumber = EscalationHost.RunNumber)
		=> Steps().MatchAutomationRulesAsync(new MatchAutomationRulesRequestV1(FakeEscalationSteps.AlertId, runNumber), Token);

	// The claim is that of the store: a rule belongs to the run that claimed it first.
	private OpsRotaPlusEscalationSteps Steps()
	{
		Dictionary<string, Func<object?[], object?>> data = new()
		{
			["GetActiveAutomationRulesAsync"] = _ => Task.FromResult<IReadOnlyList<AutomationRule>>(_rules),
		};
		Dictionary<string, Func<object?[], object?>> alerts = new()
		{
			["GetAsync"] = _ => Task.FromResult(_alertExists ? NewAlert() : null),
			["AppendEventAsync"] = arguments =>
			{
				_events.Add((AlertEvent)arguments[0]!);
				return Task.CompletedTask;
			},
			["ClaimAutomationRulesAsync"] = arguments =>
			{
				int run = (int)arguments[1]!;
				IReadOnlyList<Guid> wanted = (IReadOnlyList<Guid>)arguments[2]!;

				foreach (Guid id in wanted.Where(_ => run == _runNumber))
				{
					_claims.TryAdd(id, run);
				}

				return Task.FromResult<IReadOnlyList<Guid>>([.. wanted.Where(id => _claims.TryGetValue(id, out int owner) && owner == run)]);
			},
		};

		return new OpsRotaPlusEscalationSteps(
			ScriptedProxy.Create<IOpsRotaPlusDataOperations>(data, out _),
			ScriptedProxy.Create<IOpsRotaPlusAlertStore>(alerts, out _),
			ScriptedProxy.Create<IOpsRotaPlusSlaStore>([], out _),
			new OpsRotaPlusMessageComposer(),
			null!,
			Options.Create(_options),
			NullLogger<OpsRotaPlusEscalationSteps>.Instance);
	}

	private Alert NewAlert() => new()
	{
		Id = FakeEscalationSteps.AlertId,
		AssignmentGroupId = FakeEscalationSteps.GroupId,
		DedupKey = "disk-full",
		Status = AlertStatus.Open,
		RunNumber = _runNumber,
		Severity = AlertSeverity.High,
		Data = new JsonObject { ["host"] = "db-1" },
		OpenedAt = DateTime.UnixEpoch,
	};
}
