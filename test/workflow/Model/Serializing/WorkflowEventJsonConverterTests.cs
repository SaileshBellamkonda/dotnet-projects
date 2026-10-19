// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Proves <see cref="WorkflowEventJsonConverter"/>'s polymorphic dispatch: writing an abstract-typed
/// <see cref="WorkflowEvent"/> reference serializes as its concrete type, and reading picks the correct concrete
/// type from the <c>eventType</c> discriminator — the capability <c>WorkflowMessageTests</c> and
/// <c>WorkflowEventRecordsTests</c> deliberately leave to this class.
/// </summary>
public sealed class WorkflowEventJsonConverterTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
		Converters = { new WorkflowEventJsonConverter() },
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CanConvert_ClaimsOnlyTheAbstractBase()
	{
		WorkflowEventJsonConverter converter = new();

		Assert.True(converter.CanConvert(typeof(WorkflowEvent)));
		Assert.False(converter.CanConvert(typeof(ExecutionStartedRecord)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_ThroughAnAbstractTypedReference_SerializesAsTheConcreteType()
	{
		WorkflowEvent workflowEvent = new StepScheduledRecord { EventId = 4, Name = "SomeActivity", Version = "1.0", Input = """{"input":1}""" };

		string json = JsonSerializer.Serialize(workflowEvent, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("StepScheduled", document.RootElement.GetProperty("eventType").GetString());
		Assert.Equal("SomeActivity", document.RootElement.GetProperty("name").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_PicksTheConcreteTypeFromTheDiscriminator()
	{
		WorkflowEvent workflowEvent = JsonSerializer.Deserialize<WorkflowEvent>(
			"""{"eventType":"StepScheduled","name":"SomeActivity","version":"1.0","input":"{\"input\":1}","eventId":4,"isPlayed":false,"timestamp":"2026-01-02T03:04:05Z"}""",
			_options)!;

		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(workflowEvent);
		Assert.Equal("SomeActivity", scheduled.Name);
		Assert.Equal(4, scheduled.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_IsCaseInsensitiveOnTheDiscriminatorValue()
	{
		WorkflowEvent workflowEvent = JsonSerializer.Deserialize<WorkflowEvent>(
			"""{"eventType":"stepscheduled","name":"SomeActivity","eventId":4}""", _options)!;

		Assert.IsType<StepScheduledRecord>(workflowEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_IsCaseInsensitiveOnTheDiscriminatorPropertyName()
	{
		WorkflowEvent workflowEvent = JsonSerializer.Deserialize<WorkflowEvent>(
			"""{"EVENTTYPE":"StepScheduled","name":"SomeActivity","eventId":4}""", _options)!;

		Assert.IsType<StepScheduledRecord>(workflowEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_WithNestedObjectAndArrayPropertiesBeforeTheDiscriminator_StillFindsIt()
	{
		// The discriminator scan skips each non-matching property's value via Utf8JsonReader.Skip() rather than
		// materializing a JsonElement tree - proving it correctly skips *past* nested structures (not just
		// primitives) is the load-bearing case for that rewrite, since a primitive-only fixture would pass even
		// with a broken Skip() call.
		WorkflowEvent workflowEvent = JsonSerializer.Deserialize<WorkflowEvent>(
			"""{"nested":{"a":1,"b":[1,2,3]},"list":[{"x":true},{"y":null}],"eventType":"StepScheduled","name":"SomeActivity","eventId":4}""",
			_options)!;

		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(workflowEvent);
		Assert.Equal("SomeActivity", scheduled.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_TheClassLessExecutionFailedDiscriminator_ThrowsNotSupportedException()
	{
		NotSupportedException ex = Assert.Throws<NotSupportedException>(() =>
			JsonSerializer.Deserialize<WorkflowEvent>("""{"eventType":"ExecutionFailed","eventId":1}""", _options));

		Assert.Contains("ExecutionFailed", ex.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_AnUnrecognizedDiscriminator_ThrowsJsonException()
		=> Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WorkflowEvent>("""{"eventType":"NotARealEventType","eventId":1}""", _options));

	[Theory]
	[InlineData(WorkflowEventType.ExecutionStarted, typeof(ExecutionStartedRecord))]
	[InlineData(WorkflowEventType.ExecutionCompleted, typeof(ExecutionCompletedRecord))]
	[InlineData(WorkflowEventType.ExecutionTerminated, typeof(ExecutionTerminatedRecord))]
	[InlineData(WorkflowEventType.StepScheduled, typeof(StepScheduledRecord))]
	[InlineData(WorkflowEventType.StepCompleted, typeof(StepCompletedRecord))]
	[InlineData(WorkflowEventType.StepFailed, typeof(StepFailedRecord))]
	[InlineData(WorkflowEventType.SubWorkflowCreated, typeof(SubWorkflowCreatedRecord))]
	[InlineData(WorkflowEventType.SubWorkflowCompleted, typeof(SubWorkflowCompletedRecord))]
	[InlineData(WorkflowEventType.SubWorkflowFailed, typeof(SubWorkflowFailedRecord))]
	[InlineData(WorkflowEventType.TimerCreated, typeof(TimerCreatedRecord))]
	[InlineData(WorkflowEventType.TimerFired, typeof(TimerFiredRecord))]
	[InlineData(WorkflowEventType.TurnStarted, typeof(TurnStartedRecord))]
	[InlineData(WorkflowEventType.TurnCompleted, typeof(TurnCompletedRecord))]
	[InlineData(WorkflowEventType.EventSent, typeof(EventSentRecord))]
	[InlineData(WorkflowEventType.EventRaised, typeof(EventRaisedRecord))]
	[InlineData(WorkflowEventType.ContinueAsNew, typeof(ContinueAsNewRecord))]
	[InlineData(WorkflowEventType.ExecutionSuspended, typeof(ExecutionSuspendedRecord))]
	[InlineData(WorkflowEventType.ExecutionResumed, typeof(ExecutionResumedRecord))]
	[InlineData(WorkflowEventType.ExecutionRewound, typeof(ExecutionRewoundRecord))]
	[InlineData(WorkflowEventType.EntityCallScheduled, typeof(EntityCallScheduledRecord))]
	[InlineData(WorkflowEventType.EntityCallCompleted, typeof(EntityCallCompletedRecord))]
	[InlineData(WorkflowEventType.EntityCallFailed, typeof(EntityCallFailedRecord))]
	[InlineData(WorkflowEventType.EntityLockRequested, typeof(EntityLockRequestedRecord))]
	[InlineData(WorkflowEventType.EntityLockGranted, typeof(EntityLockGrantedRecord))]
	[InlineData(WorkflowEventType.EntityLockReleased, typeof(EntityLockReleasedRecord))]
	[InlineData(WorkflowEventType.EntityLockForceReleased, typeof(EntityLockForceReleasedRecord))]
	[InlineData(WorkflowEventType.VersionRecorded, typeof(VersionRecordedRecord))]
	[InlineData(WorkflowEventType.ApprovalRequested, typeof(ApprovalRequestedRecord))]
	[InlineData(WorkflowEventType.ApprovalResolved, typeof(ApprovalResolvedRecord))]
	[InlineData(WorkflowEventType.ApprovalCanceled, typeof(ApprovalCanceledRecord))]
	[InlineData(WorkflowEventType.ExecutionRerun, typeof(ExecutionRerunRecord))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_EveryNonExecutionFailedMember_MapsToItsExpectedConcreteType(WorkflowEventType eventType, Type expectedConcreteType)
	{
		// One template carrying the union of every record's required properties, so a single JSON body can be
		// deserialized as any of them. A record whose required set grows must be added here too, or its case
		// fails on the missing property rather than on the mapping this theory is about.
		const string Template = """{"eventType":"__EVENT_TYPE__","eventId":1,"name":"n","input":"i","instanceId":"i","taskScheduledId":1,"fireAt":"2026-01-02T03:04:05Z","timerId":1,"lockSet":["@e@a"],"replyToInstanceId":"i","lockedBy":"i","orchestrationStatus":"Completed","state":{"name":"n","orchestrationInstance":{"instanceId":"i","executionId":"e"},"orchestrationStatus":"Running"},"versionKey":"k","value":"v","approvalId":"a","groupName":"g","description":"d","timeout":"00:01:00","expiresAt":"2026-01-02T03:04:05Z","decision":"Approve","fromSequenceNumber":1,"expectedExecutionId":"e"}""";
		string json = Template.Replace("__EVENT_TYPE__", eventType.ToString(), StringComparison.Ordinal);

		WorkflowEvent workflowEvent = JsonSerializer.Deserialize<WorkflowEvent>(json, _options)!;

		Assert.IsType(expectedConcreteType, workflowEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_EveryDeclaredMember_IsCoveredByTheTheoryAbove()
	{
		// The theory enumerates its cases as hard-coded [InlineData], so it can only ever prove things about the
		// members someone remembered to list. That is the wrong failure mode for a discriminator: a member added
		// to the enum with no converter arm ships GREEN and then throws NotSupportedException at deserialize
		// time — against history that is already persisted, on an instance that will never make progress again.
		// This test closes the loop by deriving the expected set from the enum itself.
		// Read straight off the attribute metadata rather than through xUnit's own data-provider API, whose
		// signature has changed between major versions — this assertion is about the theory's declared cases,
		// which the metadata states directly.
		HashSet<WorkflowEventType> covered = [.. typeof(WorkflowEventJsonConverterTests)
			.GetMethod(nameof(Read_EveryNonExecutionFailedMember_MapsToItsExpectedConcreteType))!
			.GetCustomAttributesData()
			.Where(attribute => attribute.AttributeType == typeof(InlineDataAttribute))
			.Select(attribute => (WorkflowEventType)((IReadOnlyList<CustomAttributeTypedArgument>)attribute.ConstructorArguments[0].Value!)[0].Value!)];

		// ExecutionFailed is the one member with no concrete record, by design — see WorkflowEventType.
		HashSet<WorkflowEventType> expected = [.. Enum.GetValues<WorkflowEventType>().Where(value => value != WorkflowEventType.ExecutionFailed)];

		Assert.Equal(expected.OrderBy(value => value), covered.OrderBy(value => value));
	}
}
