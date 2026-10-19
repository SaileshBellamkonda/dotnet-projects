// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// End-to-end proof that <see cref="WorkflowJson.Wire"/> — the engine's actual production options singleton, not a
/// locally-assembled test substitute — correctly serializes a <see cref="WorkflowMessage"/> whose
/// <see cref="WorkflowMessage.Event"/> is only known through its abstract <see cref="WorkflowEvent"/> type. This
/// is the capability <c>WorkflowMessageTests</c> deliberately leaves to this class: that class proves the
/// wrapper's own property names; this proves the whole thing serializes correctly through the
/// real polymorphic pipeline, matching the golden exactly.
/// </summary>
public sealed class WorkflowJsonTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Wire_SerializesAWorkflowMessageThroughItsAbstractEventProperty_MatchingTheGolden()
	{
		WorkflowMessage message = new()
		{
			Event = new ExecutionStartedRecord { EventId = 1, Input = """{"input":true}""", Name = "GoldenTestOrchestration", Version = "1.0", Timestamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc) },
			Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
			SequenceNumber = 42,
		};

		string goldenPath = Path.Combine(WireFormatGoldenTestsPath(), "WorkflowMessage.json");
		JsonNode golden = JsonNode.Parse(File.ReadAllText(goldenPath))!;
		golden.AsObject()["event"]!.AsObject().Remove("generateNewTrace");

		string actualJson = JsonSerializer.Serialize(message, WorkflowJson.Wire);
		JsonNode actual = JsonNode.Parse(actualJson)!;

		Assert.True(JsonNode.DeepEquals(golden, actual), $"Golden: {golden}\nActual: {actual}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Wire_RoundTripsAWorkflowMessageBackToAnEquivalentEvent()
	{
		WorkflowMessage message = new()
		{
			Event = new StepScheduledRecord { EventId = 4, Name = "SomeActivity", Version = "1.0", Input = """{"input":1}""" },
			Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
			SequenceNumber = 42,
		};

		string json = JsonSerializer.Serialize(message, WorkflowJson.Wire);
		WorkflowMessage roundTripped = JsonSerializer.Deserialize<WorkflowMessage>(json, WorkflowJson.Wire)!;

		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(roundTripped.Event);
		Assert.Equal("SomeActivity", scheduled.Name);
		Assert.Equal("golden-instance", roundTripped.Instance.InstanceId);
		Assert.Equal(42, roundTripped.SequenceNumber);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WireIndented_ProducesIndentedOutput()
	{
		WorkflowInstanceId instance = new() { InstanceId = "i", ExecutionId = "e" };

		string json = JsonSerializer.Serialize(instance, WorkflowJson.WireIndented);

		Assert.Contains("\n", json, StringComparison.Ordinal);
	}

	private static string WireFormatGoldenTestsPath() => GoldBull.Workflow.Serializing.WireFormatGoldenTests._goldensDirectory;
}
