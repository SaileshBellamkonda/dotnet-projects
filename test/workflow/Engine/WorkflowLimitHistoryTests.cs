// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The limit, priority and fairness key of history records, store messages and schedules: a history written without
/// them reads with the defaults, and a default is not written, so such a history keeps its bytes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLimitHistoryTests
{
	// The shapes a history had before the fields existed.
	private const string OLD_STARTED = """{"eventType":"ExecutionStarted","name":"Order","eventId":-1,"isPlayed":false,"timestamp":"2026-01-02T03:04:05Z"}""";
	private const string OLD_CHILD = """{"eventType":"SubWorkflowCreated","instanceId":"child","name":"Ship","eventId":1,"isPlayed":false,"timestamp":"2026-01-02T03:04:05Z"}""";
	private const string OLD_STEP = """{"eventType":"StepScheduled","name":"Charge","eventId":2,"isPlayed":false,"timestamp":"2026-01-02T03:04:05Z"}""";

	[Fact]
	public void AHistoryWithoutTheFields_ReadsWithTheDefaults()
	{
		ExecutionStartedRecord started = Read<ExecutionStartedRecord>(OLD_STARTED);
		SubWorkflowCreatedRecord child = Read<SubWorkflowCreatedRecord>(OLD_CHILD);
		StepScheduledRecord step = Read<StepScheduledRecord>(OLD_STEP);

		Assert.Null(started.FairnessKey);
		Assert.Null(child.FairnessKey);
		Assert.Null(step.FairnessKey);
		Assert.Null(step.Limit);
		Assert.Null(step.Priority);
	}

	[Theory]
	[InlineData(OLD_STARTED)]
	[InlineData(OLD_CHILD)]
	[InlineData(OLD_STEP)]
	public void AHistoryWithoutTheFields_KeepsItsBytes(string json)
		=> Assert.Equal(json, Write(Read<WorkflowEvent>(json)));

	// Null, the empty key and the Normal level all say that nothing was asked for.
	[Fact]
	public void ADefaultValue_IsNotWritten()
	{
		StepScheduledRecord step = new() { EventId = 2, Name = "Charge", Priority = WorkflowStepPriority.Normal, FairnessKey = string.Empty };
		ExecutionStartedRecord started = new() { EventId = -1, Name = "Order", FairnessKey = string.Empty };
		SubWorkflowCreatedRecord child = new() { EventId = 1, FairnessKey = string.Empty };

		Assert.Null(step.Priority);
		WorkflowEvent[] records = [step, started, child];
		foreach (WorkflowEvent record in records)
		{
			string json = Write(record);
			Assert.DoesNotContain("priority", json, StringComparison.Ordinal);
			Assert.DoesNotContain("fairnessKey", json, StringComparison.Ordinal);
			Assert.DoesNotContain("limit", json, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void TheValuesOfAStep_SurviveTheHistory()
	{
		StepScheduledRecord step = new()
		{
			EventId = 2,
			Name = "Charge",
			Limit = new WorkflowStepLimit("payments", "eu"),
			Priority = WorkflowStepPriority.High,
			FairnessKey = "tenant-a",
		};

		StepScheduledRecord read = Read<StepScheduledRecord>(Write(step));

		Assert.Equal(new WorkflowStepLimit("payments", "eu"), read.Limit);
		Assert.Equal(WorkflowStepPriority.High, read.Priority);
		Assert.Equal("tenant-a", read.FairnessKey);
	}

	[Fact]
	public void TheKeyOfAnInstance_SurvivesTheHistoryAndIsReadFromTheReplayState()
	{
		ExecutionStartedRecord started = new() { EventId = -1, Name = "Order", FairnessKey = "tenant-a" };
		SubWorkflowCreatedRecord child = new() { EventId = 1, FairnessKey = "tenant-b" };

		WorkflowReplayState state = new([Read<ExecutionStartedRecord>(Write(started))]);

		Assert.Equal("tenant-a", state.FairnessKey);
		Assert.Equal("tenant-b", Read<SubWorkflowCreatedRecord>(Write(child)).FairnessKey);
		Assert.Null(new WorkflowReplayState().FairnessKey);
	}

	[Fact]
	public void AMessageThatNamesNothing_HasTheDefaults()
	{
		WorkflowOutboundMessage message = new() { TargetInstanceId = "order-1", Payload = "{}" };

		Assert.Null(message.Limit);
		Assert.Equal(WorkflowStepPriority.Normal, message.Priority);
		Assert.Null(message.FairnessKey);
		Assert.Null((message with { FairnessKey = string.Empty }).FairnessKey);
	}

	[Fact]
	public void TheEmptyKeyOfAScheduleOrASnapshot_IsNoKey()
	{
		WorkflowScheduleDefinition definition = new() { Id = "nightly", WorkflowName = "Order", FairnessKey = string.Empty };
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "order-1", ExecutionId = "1" },
			Name = "Order",
			Status = WorkflowStatus.Running,
			FairnessKey = string.Empty,
		};

		Assert.Null(definition.FairnessKey);
		Assert.Null(snapshot.FairnessKey);
		Assert.Equal("tenant-a", (definition with { FairnessKey = "tenant-a" }).FairnessKey);
		Assert.DoesNotContain("fairnessKey", JsonSerializer.Serialize(snapshot, WorkflowJson.Wire), StringComparison.Ordinal);
	}

	private static TEvent Read<TEvent>(string json)
		where TEvent : WorkflowEvent
		=> Assert.IsType<TEvent>(JsonSerializer.Deserialize<WorkflowEvent>(json, WorkflowJson.Wire), exactMatch: false);

	private static string Write(WorkflowEvent record)
		=> JsonSerializer.Serialize(record, WorkflowJson.Wire);
}
