// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The instance and the histories that the browser tests put behind the API: one execution of two steps, in each of the
/// states the screens tell apart.
/// </summary>
/// <remarks>
/// A history row is the JSON record that the engine stores, so the field names are the engine's own. The steps are
/// <c>Reserve</c> (scheduled by the record of sequence number 2) and <c>Charge</c> (5); a node of the run graph is named
/// by the sequence number of the record that introduced it.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from the browser test projects via ProjectReference.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "The repository names constants in upper snake case.")]
public static class RunFixtures
{
	/// <summary>The id of the instance.</summary>
	public const string INSTANCE_ID = "order-42";

	/// <summary>The name of the workflow.</summary>
	public const string WORKFLOW_NAME = "Order";

	/// <summary>The input of the step that was scheduled second.</summary>
	public const string CHARGE_INPUT = "Charge input";

	private static readonly DateTime _epoch = new(2026, 1, 2, 3, 0, 0, DateTimeKind.Utc);

	/// <summary>Gets the instance in a status.</summary>
	/// <param name="status">The status.</param>
	/// <param name="instanceId">The id of the instance.</param>
	/// <param name="executionId">The id of the execution the snapshot is of; <c>e-1</c> is the first.</param>
	/// <returns>The snapshot the store answers with.</returns>
	public static WorkflowSnapshot Snapshot(WorkflowStatus status, string instanceId = INSTANCE_ID, string executionId = "e-1") => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
		Name = WORKFLOW_NAME,
		Status = status,
		CreatedTime = _epoch,
		LastUpdatedTime = _epoch.AddMinutes(5),
		CompletedTime = status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated ? _epoch.AddMinutes(5) : null,
		Input = """{"orderId":42}""",
	};

	/// <summary>Gets the history of one execution that ran two steps, one after the other.</summary>
	/// <param name="ending">The status the execution ended in, or <see langword="null"/> when it is still running its second step.</param>
	/// <returns>The rows of the history.</returns>
	public static IReadOnlyList<WorkflowHistoryEnvelope> History(WorkflowStatus? ending)
	{
		List<JsonObject> records =
		[
			Record("TurnStarted"),
			Started("""{"orderId":42}"""),
			Step(0, "Reserve"),
			Record("TurnStarted"),
			Completed(0),
			Step(1, "Charge"),
		];

		if (ending is { } status)
		{
			records.Add(Record("TurnStarted"));
			records.Add(status == WorkflowStatus.Failed ? Failed(1) : Completed(1));
			records.Add(Ended(2, status));
		}

		return [.. records.Select(Row)];
	}

	/// <summary>Gets what the two steps logged, and what the workflow itself did.</summary>
	/// <returns>The entries, in the order they were written.</returns>
	public static IReadOnlyList<WorkflowLogEntry> Logs() =>
	[
		Log(1, "Order accepted", taskId: null),
		Log(2, "Reserving stock", taskId: 0),
		Log(3, "Charging the card", taskId: 1),
	];

	/// <summary>Gets a store that holds a finished execution and what it logged.</summary>
	/// <param name="status">The status it finished in.</param>
	/// <returns>The store, behind which a running API reports that it keeps logs.</returns>
	public static FakeLogWorkflowStore FinishedRunWithLogs(WorkflowStatus status = WorkflowStatus.Completed) => new()
	{
		Snapshot = Snapshot(status),
		History = History(status),
		Logs = Logs(),
	};

	/// <summary>
	/// Gets a store that holds an execution that is still running, with a change feed the test signals by hand, so that the
	/// API offers the events stream.
	/// </summary>
	/// <returns>The store.</returns>
	public static FakeChangeFeedWorkflowStore RunningRunWithFeed() => new()
	{
		Snapshot = Snapshot(WorkflowStatus.Running),
		History = History(ending: null),
	};

	/// <summary>Gets what the store says when the execution was checkpointed.</summary>
	/// <returns>The signal to hand to the feed.</returns>
	public static WorkflowChange Checkpointed() => new()
	{
		InstanceId = INSTANCE_ID,
		ExecutionId = "e-1",
		Kind = WorkflowChangeKind.Checkpointed,
	};

	/// <summary>Gets a store that holds a finished execution.</summary>
	/// <param name="status">The status it finished in.</param>
	/// <returns>The store.</returns>
	public static FakeWorkflowStore FinishedRun(WorkflowStatus status = WorkflowStatus.Completed) => new()
	{
		Snapshot = Snapshot(status),
		History = History(status),
	};

	private static WorkflowLogEntry Log(long sequenceNumber, string message, int? taskId) => new()
	{
		SequenceNumber = sequenceNumber,
		Timestamp = _epoch.AddSeconds(sequenceNumber),
		Level = WorkflowLogLevel.Information,
		Category = "Orders",
		Message = message,
		TaskId = taskId,
		StepName = taskId switch { 0 => "Reserve", 1 => "Charge", _ => null },
	};

	private static JsonObject Record(string eventType, int eventId = -1)
		=> new() { ["eventType"] = eventType, ["eventId"] = eventId };

	private static JsonObject Started(string input)
	{
		JsonObject record = Record("ExecutionStarted");
		record["name"] = WORKFLOW_NAME;
		record["input"] = input;
		record["orchestrationInstance"] = new JsonObject { ["instanceId"] = INSTANCE_ID, ["executionId"] = "e-1" };
		return record;
	}

	private static JsonObject Step(int id, string name)
	{
		JsonObject record = Record("StepScheduled", id);
		record["name"] = name;
		record["input"] = $"\"{name} input\"";
		return record;
	}

	private static JsonObject Completed(int taskId)
	{
		JsonObject record = Record("StepCompleted");
		record["taskScheduledId"] = taskId;
		record["result"] = "\"done\"";
		return record;
	}

	private static JsonObject Failed(int taskId)
	{
		JsonObject record = Record("StepFailed");
		record["taskScheduledId"] = taskId;
		record["reason"] = "The card was declined.";
		record["failureDetails"] = Failure();
		return record;
	}

	private static JsonObject Ended(int id, WorkflowStatus status)
	{
		JsonObject record = Record("ExecutionCompleted", id);
		record["orchestrationStatus"] = status.ToString();
		record["result"] = "\"result\"";

		if (status == WorkflowStatus.Failed)
		{
			record["failureDetails"] = Failure();
		}

		return record;
	}

	private static JsonObject Failure()
		=> new() { ["errorType"] = "System.InvalidOperationException", ["errorMessage"] = "The card was declined.", ["isNonRetriable"] = false };

	private static WorkflowHistoryEnvelope Row(JsonObject record, int index)
	{
		record["isPlayed"] = false;
		record["timestamp"] = _epoch.AddSeconds(index);

		return new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = record.ToJsonString() };
	}
}
