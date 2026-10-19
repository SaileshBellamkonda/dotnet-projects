// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// Histories in the shape the history endpoint returns them: each row's <c>Raw</c> carries the record's wire JSON, with
/// camel-case names and payloads as serialized strings, in the order the engine records them (turn marker, arrived
/// events, then newly scheduled work).
/// </summary>
internal static class RunGraphFixtures
{
	private static readonly DateTime _epoch = new(2026, 1, 2, 3, 0, 0, DateTimeKind.Utc);

	public static IReadOnlyList<WorkflowHistoryEventResponse> Sequential => History(
		Turn(),
		Started("""{"orderId":42}"""),
		Step(0, "Reserve"),
		Turn(),
		StepCompleted(0),
		Step(1, "Charge"),
		Turn(),
		StepCompleted(1),
		Ended(2, "Completed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> FanOutFanIn => History(
		Turn(),
		Started("{}"),
		Step(0, "Fetch"),
		Step(1, "Score"),
		Step(2, "Audit"),
		Turn(),
		StepCompleted(1),
		Turn(),
		StepCompleted(0),
		Turn(),
		StepCompleted(2),
		Step(3, "Merge"),
		Turn(),
		StepCompleted(3),
		Ended(4, "Completed"));

	// The loser of the race still has to finish before the engine completes the execution.
	public static IReadOnlyList<WorkflowHistoryEventResponse> WhenAny => History(
		Turn(),
		Started("{}"),
		Step(0, "Primary"),
		Step(1, "Backup"),
		Turn(),
		StepCompleted(0),
		Step(2, "Notify"),
		Turn(),
		StepCompleted(1),
		Turn(),
		StepCompleted(2),
		Ended(3, "Completed"));

	// A durable retry is a failed step, the back-off timer, then a new step with a new task id.
	public static IReadOnlyList<WorkflowHistoryEventResponse> DurableRetry => History(
		Turn(),
		Started("{}"),
		Step(0, "Charge"),
		Turn(),
		StepFailed(0),
		Timer(1),
		Turn(),
		TimerFired(1),
		Step(2, "Charge"),
		Turn(),
		StepCompleted(2),
		Ended(3, "Completed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> SubWorkflow => History(
		Turn(),
		Started("{}"),
		SubWorkflowCreated(0, "Ship", "order-42:0"),
		Turn(),
		SubWorkflowCompleted(0),
		SubWorkflowCreated(1, "Invoice", "order-42:1"),
		Turn(),
		SubWorkflowFailed(1),
		Ended(2, "Failed"));

	// The same as DurableRetry, with the attempt numbers a retry policy records.
	public static IReadOnlyList<WorkflowHistoryEventResponse> NumberedRetry => History(
		Turn(),
		Started("{}"),
		Step(0, "Charge", attempt: 1),
		Turn(),
		StepFailed(0),
		Timer(1),
		Turn(),
		TimerFired(1),
		Step(2, "Charge", attempt: 2),
		Turn(),
		StepCompleted(2),
		Ended(3, "Completed"));

	// The first wait receives its event, whose canceled timer still fires later; the second wait times out.
	public static IReadOnlyList<WorkflowHistoryEventResponse> EventWaitWithTimeout => History(
		Turn(),
		Started("{}"),
		Timer(0, eventName: "Approval"),
		Turn(),
		EventRaised("approval", "\"yes\""),
		Timer(1, eventName: "Receipt"),
		Turn(),
		TimerFired(1),
		Step(2, "Escalate"),
		Turn(),
		TimerFired(0),
		Turn(),
		StepCompleted(2),
		Ended(3, "Completed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> EventWithoutTimeout => History(
		Turn(),
		Started("{}"),
		Step(0, "Prepare"),
		Turn(),
		StepCompleted(0),
		Turn(),
		EventRaised("approve", "true"),
		Step(1, "Apply"),
		Turn(),
		StepCompleted(1),
		Ended(2, "Completed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> DeadlineBadge => History(
		Turn(),
		Started("{}", deadline: "2026-01-02T04:00:00Z"),
		Timer(0, isExecutionDeadline: true),
		Step(1, "Slow"),
		Turn(),
		TimerFired(0),
		Ended(2, "Failed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> EntityLocks => History(
		Turn(),
		Started("{}"),
		LockRequested(0),
		Turn(),
		LockGranted(0),
		Step(1, "Transfer"),
		Turn(),
		StepCompleted(1),
		LockReleased(2),
		EntityCall(3),
		Turn(),
		EntityCallCompleted(3),
		Ended(4, "Completed"));

	// What is stored for an execution that continued as new: an event it was seeded with and the work it scheduled. The
	// engine does not store the turn that continued it, so no completion record is here.
	public static IReadOnlyList<WorkflowHistoryEventResponse> ContinueAsNew => History(
		Turn(),
		Started("2"),
		EventRaised("tick", "1"),
		Step(0, "Poll"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> HistoryState => History(
		Turn(),
		Started("{}"),
		Step(0, "Import"),
		Turn(),
		StepCompleted(0),
		Snapshot("Completed"));

	public static IReadOnlyList<WorkflowHistoryEventResponse> Get(string name) => name switch
	{
		nameof(Sequential) => Sequential,
		nameof(FanOutFanIn) => FanOutFanIn,
		nameof(WhenAny) => WhenAny,
		nameof(DurableRetry) => DurableRetry,
		nameof(SubWorkflow) => SubWorkflow,
		nameof(EventWaitWithTimeout) => EventWaitWithTimeout,
		nameof(EventWithoutTimeout) => EventWithoutTimeout,
		nameof(DeadlineBadge) => DeadlineBadge,
		nameof(EntityLocks) => EntityLocks,
		nameof(ContinueAsNew) => ContinueAsNew,
		nameof(HistoryState) => HistoryState,
		_ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown fixture."),
	};

	/// <summary>Turns records into history rows the way the endpoint does, numbering them and stamping one second apart.</summary>
	public static IReadOnlyList<WorkflowHistoryEventResponse> History(params JsonObject[] records)
		=> [.. records.Select(Row)];

	public static JsonObject Turn() => Record("TurnStarted");

	public static JsonObject Started(string input, string? deadline = null)
	{
		JsonObject record = Record("ExecutionStarted");
		record["name"] = "Order";
		record["input"] = input;
		record["orchestrationInstance"] = new JsonObject { ["instanceId"] = "order-42", ["executionId"] = "e1" };
		if (deadline is not null)
		{
			record["deadline"] = deadline;
		}

		return record;
	}

	public static JsonObject Step(int id, string name, int? attempt = null, string? input = null)
	{
		JsonObject record = Record("StepScheduled", id);
		record["name"] = name;
		record["input"] = input ?? $"\"{name} input\"";
		if (attempt is not null)
		{
			record["attempt"] = attempt;
		}

		return record;
	}

	public static JsonObject StepCompleted(int taskId)
	{
		JsonObject record = Record("StepCompleted");
		record["taskScheduledId"] = taskId;
		record["result"] = "\"done\"";
		return record;
	}

	public static JsonObject StepFailed(int taskId)
	{
		JsonObject record = Record("StepFailed");
		record["taskScheduledId"] = taskId;
		record["reason"] = "boom";
		record["failureDetails"] = Failure("System.TimeoutException", "The call timed out.");
		return record;
	}

	public static JsonObject SubWorkflowCreated(int id, string name, string instanceId)
	{
		JsonObject record = Record("SubWorkflowCreated", id);
		record["instanceId"] = instanceId;
		record["name"] = name;
		record["input"] = "{}";
		return record;
	}

	public static JsonObject SubWorkflowCompleted(int taskId)
	{
		JsonObject record = Record("SubWorkflowCompleted");
		record["taskScheduledId"] = taskId;
		record["result"] = "\"shipped\"";
		return record;
	}

	public static JsonObject SubWorkflowFailed(int taskId)
	{
		JsonObject record = Record("SubWorkflowFailed");
		record["taskScheduledId"] = taskId;
		record["reason"] = "no stock";
		return record;
	}

	public static JsonObject Timer(int id, string? eventName = null, bool isExecutionDeadline = false)
	{
		JsonObject record = Record("TimerCreated", id);
		record["fireAt"] = "2026-01-02T04:00:00Z";
		if (eventName is not null)
		{
			record["eventName"] = eventName;
		}

		if (isExecutionDeadline)
		{
			record["isExecutionDeadline"] = true;
		}

		return record;
	}

	public static JsonObject TimerFired(int timerId)
	{
		JsonObject record = Record("TimerFired");
		record["timerId"] = timerId;
		record["fireAt"] = "2026-01-02T04:00:00Z";
		return record;
	}

	public static JsonObject EventRaised(string name, string input)
	{
		JsonObject record = Record("EventRaised");
		record["name"] = name;
		record["input"] = input;
		return record;
	}

	public static JsonObject ApprovalRequested(int id, string approvalId, string group = "finance", string description = "Pay invoice 42?")
	{
		JsonObject record = Record("ApprovalRequested", id);
		record["approvalId"] = approvalId;
		record["groupName"] = group;
		record["description"] = description;
		record["timeout"] = "1.00:00:00";
		record["expiresAt"] = "2026-01-03T03:00:00Z";
		return record;
	}

	public static JsonObject ApprovalResolved(int taskId, string approvalId, string decision, string? reason = null, string? decidedBy = null)
	{
		JsonObject record = Record("ApprovalResolved");
		record["taskScheduledId"] = taskId;
		record["approvalId"] = approvalId;
		record["decision"] = decision;
		if (reason is not null)
		{
			record["reason"] = reason;
		}

		if (decidedBy is not null)
		{
			record["decidedBy"] = decidedBy;
		}

		return record;
	}

	public static JsonObject ApprovalCanceled(int id, int taskId, string approvalId)
	{
		JsonObject record = Record("ApprovalCanceled", id);
		record["taskScheduledId"] = taskId;
		record["approvalId"] = approvalId;
		return record;
	}

	public static JsonObject LockRequested(int id)
	{
		JsonObject record = Record("EntityLockRequested", id);
		record["lockSet"] = new JsonArray("@account@a", "@account@b");
		record["replyToInstanceId"] = "order-42";
		record["taskScheduledId"] = id;
		return record;
	}

	public static JsonObject LockGranted(int taskId)
	{
		JsonObject record = Record("EntityLockGranted");
		record["taskScheduledId"] = taskId;
		return record;
	}

	public static JsonObject LockReleased(int id)
	{
		JsonObject record = Record("EntityLockReleased", id);
		record["lockedBy"] = "order-42";
		return record;
	}

	public static JsonObject EntityCall(int id)
	{
		JsonObject record = Record("EntityCallScheduled", id);
		record["instanceId"] = "@account@main";
		record["name"] = "Post";
		record["input"] = "5";
		return record;
	}

	public static JsonObject EntityCallCompleted(int taskId)
	{
		JsonObject record = Record("EntityCallCompleted");
		record["taskScheduledId"] = taskId;
		record["result"] = "10";
		return record;
	}

	public static JsonObject EntityCallFailed(int taskId)
	{
		JsonObject record = Record("EntityCallFailed");
		record["taskScheduledId"] = taskId;
		record["reason"] = "not registered";
		return record;
	}

	public static JsonObject Ended(int id, string status)
	{
		JsonObject record = Record("ExecutionCompleted", id);
		record["orchestrationStatus"] = status;
		record["result"] = "\"result\"";
		if (status == "Failed")
		{
			record["failureDetails"] = Failure("System.InvalidOperationException", "The workflow failed.");
		}

		return record;
	}

	public static JsonObject ContinuedAsNew(int id, string nextInput)
	{
		JsonObject record = Record("ContinueAsNew", id);
		record["orchestrationStatus"] = "ContinuedAsNew";
		record["result"] = nextInput;
		return record;
	}

	public static JsonObject Snapshot(string status)
	{
		JsonObject record = Record("HistoryState");
		record["state"] = new JsonObject
		{
			["orchestrationInstance"] = new JsonObject { ["instanceId"] = "order-42", ["executionId"] = "e1" },
			["name"] = "Order",
			["orchestrationStatus"] = status,
			["createdTime"] = "2026-01-02T03:00:00Z",
			["completedTime"] = "2026-01-02T03:05:00Z",
			["input"] = "snapshot input",
			["output"] = "snapshot output",
		};
		return record;
	}

	private static JsonObject Record(string eventType, int eventId = -1)
		=> new() { ["eventType"] = eventType, ["eventId"] = eventId };

	private static JsonObject Failure(string errorType, string errorMessage)
		=> new() { ["errorType"] = errorType, ["errorMessage"] = errorMessage, ["isNonRetriable"] = false };

	private static WorkflowHistoryEventResponse Row(JsonObject record, int index)
	{
		DateTime timestamp = _epoch.AddSeconds(index);
		record["isPlayed"] = false;
		record["timestamp"] = timestamp;

		JsonElement raw = JsonDocument.Parse(record.ToJsonString()).RootElement.Clone();
		return new WorkflowHistoryEventResponse
		{
			SequenceNumber = index,
			EventType = raw.GetProperty("eventType").GetString(),
			EventId = raw.GetProperty("eventId").GetInt32(),
			Timestamp = new DateTimeOffset(timestamp),
			Raw = raw,
		};
	}
}
