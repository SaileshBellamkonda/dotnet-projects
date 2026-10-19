// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves each concrete <see cref="WorkflowEvent"/> type produces the exact wire shape the
/// goldens pin (<c>test/workflow/Goldens/*.json</c>), under a plain camelCase <see cref="JsonSerializerOptions"/>
/// with no custom converter — each fixture is serialized through its own concrete, statically-known type, so the
/// polymorphic dispatch a real <c>WorkflowMessage.Event</c>-typed reference needs is deliberately out of scope
/// here (that is the job of <c>WorkflowEventJsonConverterTests</c>).
/// </summary>
/// <remarks>
/// One accepted, deliberate wire-shape deviation from the golden, called out explicitly rather than left as an
/// unremarked gap: the <c>ExecutionStartedEvent</c> golden carries a <c>generateNewTrace</c> field that the
/// engine does not model, so <see cref="ExecutionStartedRecord"/>'s fixture is compared against the golden with
/// that one field stripped from both sides before the equality check, rather than against the raw golden file.
/// </remarks>
public sealed class WorkflowEventRecordsTests
{
	private static readonly DateTime _sevenDigitFraction = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567);
	private static readonly DateTime _millisecondFraction = new(2026, 1, 2, 3, 4, 5, 123, DateTimeKind.Utc);
	private static readonly DateTime _zeroFraction = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	public static TheoryData<string, WorkflowEvent> Fixtures { get; } = BuildFixtures();

	[Theory]
	[MemberData(nameof(Fixtures))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_MatchesTheGolden(string goldenName, WorkflowEvent fixture)
	{
		ArgumentNullException.ThrowIfNull(fixture);

		string goldenPath = Path.Combine(GoldBull.Workflow.Serializing.WireFormatGoldenTests._goldensDirectory, $"{goldenName}.json");
		JsonNode golden = JsonNode.Parse(File.ReadAllText(goldenPath))!;
		if (goldenName == "ExecutionStartedEvent")
		{
			golden.AsObject().Remove("generateNewTrace");
		}

		string actualJson = JsonSerializer.Serialize(fixture, fixture.GetType(), _options);
		JsonNode actual = JsonNode.Parse(actualJson)!;

		Assert.True(JsonNode.DeepEquals(golden, actual), $"'{goldenName}' serialized shape no longer matches its golden.\nGolden: {golden}\nActual: {actual}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinueAsNewRecord_InheritsFromExecutionCompletedRecord()
		=> Assert.True(typeof(ExecutionCompletedRecord).IsAssignableFrom(typeof(ContinueAsNewRecord)));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ARetryDelay_KeepsTheAttemptItFollows()
	{
		TimerCreatedRecord delay = new() { EventId = 1, FireAt = _zeroFraction, RetryAttempt = 2 };

		string json = JsonPayloadSerializer.Default.Serialize(delay)!;
		TimerCreatedRecord read = Assert.IsType<TimerCreatedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Contains("\"retryAttempt\":2", json, StringComparison.Ordinal);
		Assert.Equal(2, read.RetryAttempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ATurnWithGlobalResults_KeepsThem()
	{
		GlobalStepResult result = new() { TaskId = 2, Step = "$global/Hash", Name = "fingerprint", Result = "value" };
		TurnStartedRecord turn = new() { EventId = -1, GlobalResults = [result] };

		string json = JsonPayloadSerializer.Default.Serialize(turn)!;
		TurnStartedRecord read = Assert.IsType<TurnStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Equal(result, Assert.Single(read.GlobalResults!));
		Assert.Contains("\"globalResults\":[{\"taskId\":2,\"step\":\"$global/Hash\",\"name\":\"fingerprint\",\"result\":\"value\"}]", json, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ATurnWithoutGlobalResults_WritesNothingNew()
	{
		string json = JsonPayloadSerializer.Default.Serialize(new TurnStartedRecord { EventId = -1 })!;

		Assert.DoesNotContain("globalResults", json, StringComparison.Ordinal);
		Assert.Null(Assert.IsType<TurnStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent))).GlobalResults);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryEventTypeMemberExceptExecutionFailed_HasExactlyOneConcreteRecord()
	{
		Type[] concreteRecordTypes = [.. typeof(WorkflowEvent).Assembly.GetTypes()
			.Where(type => type is { IsAbstract: false, IsClass: true } && typeof(WorkflowEvent).IsAssignableFrom(type))];

		WorkflowEventType[] mappedTypes = [.. concreteRecordTypes
			.Select(type => ((WorkflowEvent)RuntimeHelpers.GetUninitializedObject(type)).EventType)
			.Distinct()
			.OrderBy(value => value)];

		WorkflowEventType[] expected = [.. Enum.GetValues<WorkflowEventType>().Where(value => value != WorkflowEventType.ExecutionFailed).OrderBy(value => value)];

		Assert.Equal(expected, mappedTypes);
	}

	private static TheoryData<string, WorkflowEvent> BuildFixtures()
	{
		TheoryData<string, WorkflowEvent> data = [];
		foreach ((string name, WorkflowEvent evt) in BuildEngineFixtures())
		{
			data.Add(name, evt);
		}

		return data;
	}

	/// <summary>
	/// The engine-side fixtures, each paired with the golden it must reproduce.
	/// </summary>
	/// <returns>Each fixture, keyed by golden file name.</returns>
	/// <remarks>
	/// Internal rather than private so <c>WireFormatGoldenTests</c> can serialize the <em>same</em> objects through
	/// the production options singleton and compare them against the same goldens in one run. Sharing the
	/// fixtures is the point: two independently-built fixture sets could drift apart and still both pass.
	/// </remarks>
	internal static List<(string Name, WorkflowEvent Event)> BuildEngineFixtures()
	{
		FailureDetails failure = new("System.InvalidOperationException", "test failure", stackTrace: null, innerFailure: null, isNonRetriable: false);
		(string Name, WorkflowEvent Event)[] fixtures =
		[
			("ExecutionStartedEvent", new ExecutionStartedRecord { EventId = 1, Input = """{"input":true}""" }),
			("ExecutionCompletedEvent", new ExecutionCompletedRecord { EventId = 2, Result = "\"done\"", Status = WorkflowStatus.Completed, FailureDetails = failure }),
			("ExecutionTerminatedEvent", new ExecutionTerminatedRecord { EventId = 3, Input = "terminated by test" }),
			("StepScheduledEvent", new StepScheduledRecord { EventId = 4, Name = "SomeActivity", Version = "1.0", Input = """{"input":1}""", Attempt = 2 }),
			("StepCompletedEvent", new StepCompletedRecord { EventId = 5, TaskScheduledId = 4, Result = "\"result\"" }),
			("StepFailedEvent", new StepFailedRecord { EventId = 6, TaskScheduledId = 4, Reason = "reason", Details = "details", FailureDetails = failure }),
			("SubWorkflowCreatedEvent", new SubWorkflowCreatedRecord { EventId = 7 }),
			("SubWorkflowCreatedHiddenEvent", new SubWorkflowCreatedRecord { EventId = 7, IsHidden = true }),
			("SubWorkflowCompletedEvent", new SubWorkflowCompletedRecord { EventId = 8, TaskScheduledId = 7, Result = "\"sub result\"" }),
			("SubWorkflowFailedEvent", new SubWorkflowFailedRecord { EventId = 9, TaskScheduledId = 7, Reason = "reason", Details = "details", FailureDetails = failure }),
			("TimerCreatedEvent", new TimerCreatedRecord { EventId = 10, FireAt = _sevenDigitFraction }),
			("TimerFiredEvent", new TimerFiredRecord { EventId = 11, TimerId = 10, FireAt = _millisecondFraction }),
			("TurnStartedEvent", new TurnStartedRecord { EventId = 12 }),
			("TurnStartedWithGlobalResultsEvent", new TurnStartedRecord
			{
				EventId = 34,
				GlobalResults = [new GlobalStepResult { TaskId = 3, Step = "$global/Hash", Name = "order-fingerprint", Result = "golden hash" }],
			}),
			("TurnCompletedEvent", new TurnCompletedRecord { EventId = 13 }),
			("EventSentEvent", new EventSentRecord { EventId = 14, InstanceId = "target-instance", Name = "SomeEvent", Input = """{"x":1}""" }),
			("EventRaisedEvent", new EventRaisedRecord { EventId = 15, Name = "SomeEvent", Input = """{"x":1}""" }),
			("ContinueAsNewEvent", new ContinueAsNewRecord { EventId = 16, Result = """{"newInput":true}""", Status = WorkflowStatus.ContinuedAsNew }),
			("ExecutionSuspendedEvent", new ExecutionSuspendedRecord { EventId = 19, Reason = "suspend reason" }),
			("ExecutionResumedEvent", new ExecutionResumedRecord { EventId = 20, Reason = "resume reason" }),
			("ExecutionRewoundEvent", new ExecutionRewoundRecord { EventId = 21, Reason = "rewind reason" }),
			("EntityCallScheduledEvent", new EntityCallScheduledRecord
			{
				EventId = 22,
				InstanceId = "@golden-entity@golden-key",
				Name = "add",
				Input = "golden input",
				ReplyToInstanceId = "golden-instance",
				ReplyToExecutionId = "golden-execution",
			}),
			("EntityCallCompletedEvent", new EntityCallCompletedRecord { EventId = 23, TaskScheduledId = 22, Result = "golden result" }),
			("EntityCallFailedEvent", new EntityCallFailedRecord { EventId = 24, TaskScheduledId = 22, Reason = "entity failure", FailureDetails = failure }),
			("EntityLockRequestedEvent", new EntityLockRequestedRecord
			{
				EventId = 25,
				LockSet = ["@golden-entity@a", "@golden-entity@b"],
				ReplyToInstanceId = "golden-instance",
				ReplyToExecutionId = "golden-execution",
				TaskScheduledId = 25,
			}),
			("EntityLockGrantedEvent", new EntityLockGrantedRecord { EventId = 26, TaskScheduledId = 25 }),
			("EntityLockReleasedEvent", new EntityLockReleasedRecord { EventId = 27, LockedBy = "golden-instance" }),
			("EntityLockForceReleasedEvent", new EntityLockForceReleasedRecord { EventId = 28, LockedBy = "golden-instance", Reason = "golden reason" }),
			("VersionRecordedEvent", new VersionRecordedRecord { EventId = 29, VersionKey = "golden-key", Value = "v2" }),
			("ApprovalRequestedEvent", new ApprovalRequestedRecord
			{
				EventId = 30,
				ApprovalId = "golden-approval",
				GroupName = "golden-group",
				Description = "golden description",
				Timeout = TimeSpan.FromHours(1),
				ExpiresAt = _sevenDigitFraction,
			}),
			("ApprovalResolvedEvent", new ApprovalResolvedRecord
			{
				EventId = 31,
				TaskScheduledId = 30,
				ApprovalId = "golden-approval",
				Decision = ApprovalDecision.Deny,
				Reason = "golden reason",
				DecidedBy = "golden-user",
			}),
			("ApprovalCanceledEvent", new ApprovalCanceledRecord { EventId = 32, TaskScheduledId = 30, ApprovalId = "golden-approval" }),
			("ExecutionRerunEvent", new ExecutionRerunRecord { EventId = 33, FromSequenceNumber = 7, ExpectedExecutionId = "golden-execution", Reason = "golden reason" }),
		];

		foreach ((_, WorkflowEvent evt) in fixtures)
		{
			evt.Timestamp = _zeroFraction;
		}

		return [.. fixtures];
	}
}
