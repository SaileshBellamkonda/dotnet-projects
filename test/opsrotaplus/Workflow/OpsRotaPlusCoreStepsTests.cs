// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the rule lookup, next resource and escalation level steps over fake data operations and a fake alert store.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusCoreStepsTests
{
	private const string Always = """{"true": []}""";
	private const string HighPriority = """{"==": [{"var": "priority"}, 1]}""";
	private const string Broken = """{"no_such_operator": []}""";

	private static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly Guid Third = Guid.Parse("00000000-0000-0000-0000-000000000003");

	private readonly CapturingLogger _logger = new();

	[Fact]
	public async Task GetApplicableAutomationRule_ReturnsTheFirstMatchByOrder()
	{
		OpsRotaPlusCoreSteps steps = StepsWithRules(Rule(Third, 3, Always), Rule(First, 1, HighPriority), Rule(Second, 2, Always));

		Guid? matched = await steps.GetApplicableAutomationRuleAsync(Ticket(priority: 1), cancellationToken: TestContext.Current.CancellationToken);
		Guid? unmatched = await steps.GetApplicableAutomationRuleAsync(Ticket(priority: 2), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(First, matched);
		Assert.Equal(Second, unmatched);
	}

	// Orders are not unique and one call answers one rule, so the next call starts after the whole tie.
	[Fact]
	public async Task GetApplicableAutomationRule_Tie_ReturnsTheLowestIdAndSkipsTheRest()
	{
		OpsRotaPlusCoreSteps steps = StepsWithRules(Rule(Second, 1, Always), Rule(First, 1, Always), Rule(Third, 2, Always));

		Guid? first = await steps.GetApplicableAutomationRuleAsync(Ticket(1), cancellationToken: TestContext.Current.CancellationToken);
		Guid? next = await steps.GetApplicableAutomationRuleAsync(Ticket(1), lastProcessedRuleOrder: 1, TestContext.Current.CancellationToken);

		Assert.Equal(First, first);
		Assert.Equal(Third, next);
	}

	[Fact]
	public async Task GetApplicableAutomationRule_BrokenCondition_IsNotRunAndIsLogged()
	{
		OpsRotaPlusCoreSteps steps = StepsWithRules(Rule(First, 1, Broken));

		Guid? matched = await steps.GetApplicableAutomationRuleAsync(Ticket(1), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(matched);
		Assert.Contains(First.ToString(), Assert.Single(_logger.Warnings), StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetApplicableAutomationRule_InactiveRule_IsPassedOver()
	{
		OpsRotaPlusCoreSteps steps = StepsWithRules(Rule(First, 1, Always) with { IsActive = false });

		Assert.Null(await steps.GetApplicableAutomationRuleAsync(Ticket(1), cancellationToken: TestContext.Current.CancellationToken));
	}

	// The step input is recorded masked, so the condition has to see the same values on a replay.
	[Fact]
	public async Task GetApplicableAutomationRule_JudgesTheMaskedTicket()
	{
		OpsRotaPlusCoreSteps steps = StepsWithRules(Rule(First, 1, """{"==": [{"var": "caller"}, "jane@example.com"]}"""));
		JsonNode ticket = new JsonObject { ["caller"] = "jane@example.com" };

		Assert.Null(await steps.GetApplicableAutomationRuleAsync(ticket!, cancellationToken: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task GetApplicableEscalationMatrixId_ReturnsTheNextMatchingLevel()
	{
		OpsRotaPlusCoreSteps steps = StepsWithLevels(Level(Third, 3, Always), Level(Second, 2, HighPriority), Level(First, 1, Always));

		Guid? first = await steps.GetApplicableEscalationMatrixIdAsync(GroupId, Ticket(2), cancellationToken: TestContext.Current.CancellationToken);
		Guid? next = await steps.GetApplicableEscalationMatrixIdAsync(GroupId, Ticket(2), lastProcessedLevel: 1, TestContext.Current.CancellationToken);
		Guid? end = await steps.GetApplicableEscalationMatrixIdAsync(GroupId, Ticket(2), lastProcessedLevel: 3, TestContext.Current.CancellationToken);

		Assert.Equal(First, first);
		Assert.Equal(Third, next);
		Assert.Null(end);
	}

	// Nobody being paged is worse than one person too many, so a level with a broken condition notifies.
	[Fact]
	public async Task GetApplicableEscalationMatrixId_BrokenCondition_MatchesAndIsLogged()
	{
		OpsRotaPlusCoreSteps steps = StepsWithLevels(Level(First, 1, Broken));

		Guid? matched = await steps.GetApplicableEscalationMatrixIdAsync(GroupId, Ticket(1), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(First, matched);
		Assert.Contains(First.ToString(), Assert.Single(_logger.Warnings), StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetApplicableEscalationMatrixId_InactiveLevel_IsPassedOver()
	{
		OpsRotaPlusCoreSteps steps = StepsWithLevels(Level(First, 1, Always) with { IsActive = false });

		Assert.Null(await steps.GetApplicableEscalationMatrixIdAsync(GroupId, Ticket(1), cancellationToken: TestContext.Current.CancellationToken));
	}

	// The store's turn takes one instant, so the start of the window is what the person has to be on shift for.
	[Fact]
	public async Task GetNextAvailableResource_AsksTheStoreAtTheStartTimeInUtc()
	{
		object?[] asked = [];
		IOpsRotaPlusAlertStore store = SingleMethodProxy.Create<IOpsRotaPlusAlertStore>(nameof(IOpsRotaPlusAlertStore.GetNextOnCallAsync), arguments =>
		{
			asked = arguments;
			return Task.FromResult<Guid?>(Second);
		});
		OpsRotaPlusCoreSteps steps = new(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(string.Empty, _ => null), store, _logger);
		DateTimeOffset start = new(2026, 3, 1, 10, 0, 0, TimeSpan.FromHours(2));

		Guid? resource = await steps.GetNextAvailableResourceAsync(GroupId, start, start.AddHours(8), [First], TestContext.Current.CancellationToken);

		Assert.Equal(Second, resource);
		Assert.Equal(GroupId, asked[0]);
		Assert.Equal(new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), asked[1]);
		Assert.Equal(DateTimeKind.Utc, ((DateTime)asked[1]!).Kind);
		Assert.Equal([First], Assert.IsAssignableFrom<IReadOnlyCollection<Guid>>(asked[2]));
	}

	private static MaskedJson Ticket(int priority)
		=> new(new JsonObject { ["priority"] = priority });

	private static AutomationRule Rule(Guid id, int order, string condition)
		=> new()
		{
			Id = id,
			Order = order,
			Conditions = JsonNode.Parse(condition)!,
			Tool = AutomationTool.Workflow,
			IsActive = true,
			Metadata = new JsonObject(),
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		};

	private static EscalationMatrix Level(Guid id, int level, string condition)
		=> new()
		{
			Id = id,
			AssignmentGroupId = GroupId,
			Level = level,
			DelaySeconds = 0,
			Action = EscalationAction.Notify,
			Conditions = JsonNode.Parse(condition)!,
			IsActive = true,
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		};

	private OpsRotaPlusCoreSteps StepsWithRules(params AutomationRule[] rules)
		=> Steps(nameof(IOpsRotaPlusDataOperations.GetActiveAutomationRulesAsync), _ => Task.FromResult<IReadOnlyList<AutomationRule>>(rules));

	private OpsRotaPlusCoreSteps StepsWithLevels(params EscalationMatrix[] levels)
		=> Steps(nameof(IOpsRotaPlusDataOperations.GetEscalationMatricesByAssignmentGroupIdAsync), arguments =>
		{
			Assert.Equal(GroupId, arguments[0]);
			return Task.FromResult<IReadOnlyList<EscalationMatrix>>(levels);
		});

	private OpsRotaPlusCoreSteps Steps(string method, Func<object?[], object?> answer)
		=> new(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(method, answer), SingleMethodProxy.Create<IOpsRotaPlusAlertStore>(string.Empty, _ => null), _logger);

	private sealed class CapturingLogger : ILogger<OpsRotaPlusCoreSteps>
	{
		public List<string> Warnings { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel)
			=> true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Warning)
			{
				Warnings.Add(formatter(state, exception));
			}
		}
	}
}
