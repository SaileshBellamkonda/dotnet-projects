// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the wire shape of the persisted W3C trace context that the engine's tracing adds to five history records —
/// <see cref="ExecutionStartedRecord"/>,
/// <see cref="StepScheduledRecord"/>, <see cref="EventRaisedRecord"/>, <see cref="ExecutionRewoundRecord"/> and
/// <see cref="TimerCreatedRecord"/>.
/// </summary>
/// <remarks>
/// One file for all five rather than five additions, because the single fact being proven is the same one in every
/// case and it is the fact the whole slice rests on: <strong>both properties vanish from the wire when unset.</strong>
/// None of them appears in any of the 25 goldens, so if they serialized when null every golden would gain two
/// fields and the frozen wire contract would break — see <c>WireFormatGoldenTests</c>. Follows the pattern
/// <c>ExecutionRewoundRecordTests</c> established for exactly this kind of post-golden nullable addition.
/// </remarks>
public sealed class TraceContextWireTests
{
	private const string TRACE_PARENT = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
	private const string TRACE_STATE = "vendor=value";

	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	/// <summary>Gets one record of each targeted kind, with a trace context set.</summary>
	public static TheoryData<string, WorkflowEvent> Stamped => new()
	{
		{ nameof(ExecutionStartedRecord), new ExecutionStartedRecord { EventId = 1, Name = "Greeter", TraceParent = TRACE_PARENT, TraceState = TRACE_STATE } },
		{ nameof(StepScheduledRecord), new StepScheduledRecord { EventId = 2, Name = "SomeActivity", TraceParent = TRACE_PARENT, TraceState = TRACE_STATE } },
		{ nameof(EventRaisedRecord), new EventRaisedRecord { EventId = 3, Name = "Approved", TraceParent = TRACE_PARENT, TraceState = TRACE_STATE } },
		{ nameof(ExecutionRewoundRecord), new ExecutionRewoundRecord { EventId = 4, Reason = "retry", TraceParent = TRACE_PARENT, TraceState = TRACE_STATE } },
		{ nameof(TimerCreatedRecord), new TimerCreatedRecord { EventId = 5, FireAt = DateTime.UnixEpoch, TraceParent = TRACE_PARENT, TraceState = TRACE_STATE } },
	};

	public static TheoryData<string, WorkflowEvent> Unstamped => new()
	{
		{ nameof(ExecutionStartedRecord), new ExecutionStartedRecord { EventId = 1, Name = "Greeter" } },
		{ nameof(StepScheduledRecord), new StepScheduledRecord { EventId = 2, Name = "SomeActivity" } },
		{ nameof(EventRaisedRecord), new EventRaisedRecord { EventId = 3, Name = "Approved" } },
		{ nameof(ExecutionRewoundRecord), new ExecutionRewoundRecord { EventId = 4, Reason = "retry" } },
		{ nameof(TimerCreatedRecord), new TimerCreatedRecord { EventId = 5, FireAt = DateTime.UnixEpoch } },
	};

	[Theory]
	[MemberData(nameof(Stamped))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_IncludesTraceContextWhenSet(string recordName, WorkflowEvent record)
	{
		ArgumentNullException.ThrowIfNull(record);

		string json = JsonSerializer.Serialize(record, record.GetType(), _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal(TRACE_PARENT, document.RootElement.GetProperty("traceParent").GetString());
		Assert.Equal(TRACE_STATE, document.RootElement.GetProperty("traceState").GetString());
		Assert.NotNull(recordName);
	}

	[Theory]
	[MemberData(nameof(Unstamped))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsTraceContextWhenNotSet(string recordName, WorkflowEvent record)
	{
		ArgumentNullException.ThrowIfNull(record);

		// The load-bearing case: every golden was captured before these existed, so serializing them as null would
		// add two fields to all 25 and break the frozen wire contract.
		string json = JsonSerializer.Serialize(record, record.GetType(), _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("traceParent", out _));
		Assert.False(document.RootElement.TryGetProperty("traceState", out _));
		Assert.NotNull(recordName);
	}

	[Theory]
	[MemberData(nameof(Stamped))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_PreservesTraceContext(string recordName, WorkflowEvent record)
	{
		ArgumentNullException.ThrowIfNull(record);

		string json = JsonSerializer.Serialize(record, record.GetType(), _options);
		WorkflowEvent? read = (WorkflowEvent?)JsonSerializer.Deserialize(json, record.GetType(), _options);

		Assert.NotNull(read);
		Assert.Equal(TRACE_PARENT, TraceParentOf(read));
		Assert.NotNull(recordName);
	}

	private static string? TraceParentOf(WorkflowEvent record) => record switch
	{
		ExecutionStartedRecord started => started.TraceParent,
		StepScheduledRecord scheduled => scheduled.TraceParent,
		EventRaisedRecord raised => raised.TraceParent,
		ExecutionRewoundRecord rewound => rewound.TraceParent,
		TimerCreatedRecord timer => timer.TraceParent,
		_ => null,
	};
}
