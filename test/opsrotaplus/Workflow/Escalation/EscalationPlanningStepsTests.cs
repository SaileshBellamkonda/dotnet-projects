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
/// Tests the steps that read an alert, plan its levels, find the recipients of a level, close the escalation and record
/// events, over fake data operations and a fake alert store.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationPlanningStepsTests
{
	private const int Run = 4;
	private const string Always = """{"true": []}""";

	private static readonly Guid AlertId = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
	private static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	private static readonly Guid TeamId = Guid.Parse("00000000-0000-0000-0000-0000000000b0");
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly Guid Third = Guid.Parse("00000000-0000-0000-0000-000000000003");

	private readonly Dictionary<string, Func<object?[], object?>> _data = [];
	private readonly Dictionary<string, Func<object?[], object?>> _alerts = [];
	private readonly List<AlertEvent> _events = [];
	private readonly OpsRotaPlusStepsOptions _options = new();
	private Alert? _alert = NewAlert(AlertStatus.Open, Run);
	private ScriptedProxy _store = null!;

	public EscalationPlanningStepsTests()
	{
		_alerts["GetAsync"] = _ => Task.FromResult(_alert);
		_alerts["AppendEventAsync"] = arguments =>
		{
			_events.Add((AlertEvent)arguments[0]!);
			return Task.CompletedTask;
		};
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(Run, false)]
	[InlineData(Run + 1, true)]
	public async Task OpenAlert_AnswersWhatTheAlertIs_AndWhetherANewerRunHoldsIt(int held, bool superseded)
	{
		_alert = NewAlert(AlertStatus.Acknowledged, held) with { AssigneeUserId = First };

		AlertStateV1 state = await Steps().OpenAlertAsync(new OpenAlertRequestV1(AlertId, Run), Token);

		Assert.Equal(new AlertStateV1(AlertStatus.Acknowledged, GroupId, First, superseded), state);
	}

	// There is nothing left to do for an alert that is gone, and a step that failed here would be retried for ever.
	[Fact]
	public async Task OpenAlert_UnknownAlert_AnswersSuperseded()
	{
		_alert = null;

		Assert.True((await Steps().OpenAlertAsync(new OpenAlertRequestV1(AlertId, Run), Token)).Superseded);
	}

	[Fact]
	public async Task AssignOnCall_HandsTheRunNumberToTheStore()
	{
		_alerts["AssignOnCallAsync"] = _ => Task.FromResult<Guid?>(First);

		Guid? assigned = await Steps().AssignOnCallAsync(new AssignOnCallRequestV1(AlertId, Run, GroupId), Token);

		Assert.Equal(First, assigned);
		object?[] arguments = Assert.Single(_store.Calls, call => call.Method == "AssignOnCallAsync").Arguments;
		Assert.Equal([AlertId, GroupId, Run], arguments.Take(3));
	}

	[Fact]
	public async Task PlanLevels_AnswersTheActiveMatchingLevels_InOrder_FromTheStoredData()
	{
		EscalationMatrix late = Matrix(Third, 2, Always) with { TargetOnCall = true };
		_data["GetEscalationMatricesByAssignmentGroupIdAsync"] = _ => Matrices(
			late,
			Matrix(Second, 1, """{"==": [{"var": "caller"}, "jane@example.com"]}""") with { TargetUserId = First },
			Matrix(First, 1, """{"==": [{"var": "caller"}, "other"]}"""),
			Matrix(First, 3, Always) with { IsActive = false });

		IReadOnlyList<EscalationLevelV1> levels = await Steps().PlanLevelsAsync(new PlanLevelsRequestV1(AlertId, Run, GroupId), Token);

		Assert.Equal(
			[
				new EscalationLevelV1(Second, 1, 60, EscalationAction.Notify, First, null, false, NotificationType.Email),
				new EscalationLevelV1(Third, 2, 60, EscalationAction.Notify, null, null, true, NotificationType.Email),
			],
			levels);
		Assert.Empty(_events);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PlanLevels_NoLevelOrNoneThatMatches_AnswersNoLevel(bool withUnmatched)
	{
		_data["GetEscalationMatricesByAssignmentGroupIdAsync"] = _ => withUnmatched
			? Matrices(Matrix(First, 1, """{"==": [1, 2]}"""))
			: Matrices();

		Assert.Empty(await Steps().PlanLevelsAsync(new PlanLevelsRequestV1(AlertId, Run, GroupId), Token));
	}

	[Fact]
	public async Task PlanLevels_BrokenCondition_KeepsTheLevelAndRecordsIt()
	{
		_data["GetEscalationMatricesByAssignmentGroupIdAsync"] = _ => Matrices(Matrix(First, 1, """{"no_such_operator": []}"""));

		IReadOnlyList<EscalationLevelV1> levels = await Steps().PlanLevelsAsync(new PlanLevelsRequestV1(AlertId, Run, GroupId), Token);

		Assert.Equal(First, Assert.Single(levels).MatrixId);
		AlertEvent recorded = Assert.Single(_events);
		Assert.Equal((AlertId, Run, AlertEventKind.ConditionInvalid, $"Escalation level {First}"), (recorded.AlertId, recorded.RunNumber, recorded.Kind, recorded.Detail));
	}

	[Fact]
	public async Task PlanLevels_SupersededRun_ReadsNoLevelAndRecordsNothing()
	{
		_alert = NewAlert(AlertStatus.Open, Run + 1);

		Assert.Empty(await Steps().PlanLevelsAsync(new PlanLevelsRequestV1(AlertId, Run, GroupId), Token));
		Assert.Empty(_events);
	}

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task ResolveRecipients_UserTarget_AnswersTheUserOnlyWhenActive(bool active, int expected)
	{
		Level(Matrix(Third, 1, Always) with { TargetUserId = First });
		_data["GetUserByIdAsync"] = _ => Task.FromResult<User?>(NewUser(First, active));

		ResolveRecipientsResultV1 result = await ResolveAsync();

		Assert.Equal(expected, result.UserIds.Count);
		Assert.False(result.Superseded);
	}

	[Fact]
	public async Task ResolveRecipients_GroupTarget_AnswersTheActiveMembersUpToTheCap()
	{
		Level(Matrix(Third, 1, Always) with { TargetGroupId = TeamId });
		_data["GetActiveUsersInGroupAsync"] = _ => Task.FromResult<IReadOnlyList<User>>([NewUser(Third, true), NewUser(First, false), NewUser(Second, true), NewUser(AlertId, true)]);
		_options.MaxRecipientsPerLevel = 2;

		ResolveRecipientsResultV1 result = await ResolveAsync();

		Assert.Equal([Second, Third], result.UserIds);
	}

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task ResolveRecipients_OnCallTarget_AssignsThePersonOnCallOfTheLevelsGroup(bool onShift, int expected)
	{
		Level(Matrix(Third, 1, Always) with { TargetOnCall = true });
		_alerts["AssignOnCallAsync"] = _ => Task.FromResult<Guid?>(onShift ? First : null);

		ResolveRecipientsResultV1 result = await ResolveAsync();

		Assert.Equal(expected, result.UserIds.Count);
		object?[] arguments = Assert.Single(_store.Calls, call => call.Method == "AssignOnCallAsync").Arguments;
		Assert.Equal([AlertId, GroupId, Run], arguments.Take(3));
	}

	[Fact]
	public async Task ResolveRecipients_LevelGone_AnswersNobody()
	{
		_data["GetEscalationMatrixByIdAsync"] = _ => Task.FromResult<EscalationMatrix?>(null);

		ResolveRecipientsResultV1 result = await ResolveAsync();

		Assert.Empty(result.UserIds);
		Assert.False(result.Superseded);
	}

	[Fact]
	public async Task ResolveRecipients_SupersededRun_AssignsNobody()
	{
		_alert = NewAlert(AlertStatus.Open, Run + 1);

		ResolveRecipientsResultV1 result = await ResolveAsync();

		Assert.True(result.Superseded);
		Assert.Empty(result.UserIds);
	}

	// The store marks only an open alert of this run; the step answers whatever the alert is after that write.
	[Theory]
	[InlineData(AlertStatus.Unacknowledged, Run, false)]
	[InlineData(AlertStatus.Acknowledged, Run, false)]
	[InlineData(AlertStatus.Open, Run + 1, true)]
	public async Task CloseEscalation_AnswersTheAlertAfterTheConditionalWrite(AlertStatus status, int held, bool superseded)
	{
		_alerts["MarkUnacknowledgedAsync"] = _ => Task.FromResult<Alert?>(NewAlert(status, held));

		AlertStateV1 state = await Steps().CloseEscalationAsync(new CloseEscalationRequestV1(AlertId, Run), Token);

		Assert.Equal((status, superseded), (state.Status, state.Superseded));
		object?[] arguments = Assert.Single(_store.Calls).Arguments;
		Assert.Equal([AlertId, Run], arguments.Take(2));
	}

	[Theory]
	[InlineData(Run, true)]
	[InlineData(Run + 1, false)]
	public async Task RecordAlertEvent_RecordsForTheCurrentRunOnly(int held, bool recorded)
	{
		_alert = NewAlert(AlertStatus.Open, held);

		bool answer = await Steps().RecordAlertEventAsync(new RecordAlertEventRequestV1(AlertId, Run, AlertEventKind.NoRecipient, "Level 2"), Token);

		Assert.Equal(recorded, answer);
		Assert.Equal(recorded ? 1 : 0, _events.Count);
		Assert.All(_events, entry => Assert.Equal((AlertEventKind.NoRecipient, "Level 2", null), (entry.Kind, entry.Detail, entry.ActorUserId)));
	}

	private OpsRotaPlusEscalationSteps Steps()
		=> new(
			ScriptedProxy.Create<IOpsRotaPlusDataOperations>(_data, out _),
			ScriptedProxy.Create<IOpsRotaPlusAlertStore>(_alerts, out _store),
			ScriptedProxy.Create<IOpsRotaPlusSlaStore>([], out _),
			new OpsRotaPlusMessageComposer(),
			null!,
			Options.Create(_options),
			NullLogger<OpsRotaPlusEscalationSteps>.Instance);

	private void Level(EscalationMatrix matrix)
		=> _data["GetEscalationMatrixByIdAsync"] = _ => Task.FromResult<EscalationMatrix?>(matrix);

	private Task<ResolveRecipientsResultV1> ResolveAsync()
		=> Steps().ResolveRecipientsAsync(new ResolveRecipientsRequestV1(AlertId, Run, Third), Token);

	private static Task<IReadOnlyList<EscalationMatrix>> Matrices(params EscalationMatrix[] matrices)
		=> Task.FromResult<IReadOnlyList<EscalationMatrix>>(matrices);

	private static Alert NewAlert(AlertStatus status, int runNumber) => new()
	{
		Id = AlertId,
		AssignmentGroupId = GroupId,
		DedupKey = "disk-full",
		Status = status,
		RunNumber = runNumber,
		Severity = AlertSeverity.High,
		Data = new JsonObject { ["caller"] = "jane@example.com" },
		OpenedAt = DateTime.UnixEpoch,
	};

	private static EscalationMatrix Matrix(Guid id, int level, string conditions) => new()
	{
		Id = id,
		AssignmentGroupId = GroupId,
		Level = level,
		DelaySeconds = 60,
		Action = EscalationAction.Notify,
		NotificationType = NotificationType.Email,
		Conditions = JsonNode.Parse(conditions)!,
		IsActive = true,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};

	private static User NewUser(Guid id, bool active) => new()
	{
		Id = id,
		UserId = id.ToString("N"),
		Email = "person@example.com",
		Metadata = new JsonObject(),
		IsActive = active,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};
}
