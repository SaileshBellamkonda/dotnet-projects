// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the properties <see cref="ExecutionStartedRecord"/> needs to carry a sub-workflow's parent
/// linkage and instance-creation tags forward into a replayed <see cref="WorkflowSnapshot"/>, and a rewound
/// execution's predecessors — none of these fields appears in the golden
/// (<c>test/workflow/Goldens/ExecutionStartedEvent.json</c> was captured from a fixture that left them unset), so
/// their wire shape is asserted directly here rather than via golden comparison.
/// </summary>
public sealed class ExecutionStartedRecordTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesTheParentInstanceFieldNameForParent()
	{
		ExecutionStartedRecord started = new()
		{
			EventId = 1,
			Parent = new ParentWorkflowInfo
			{
				Name = "ParentOrchestration",
				Version = "1.0",
				TaskScheduleId = 3,
				Instance = new WorkflowInstanceId { InstanceId = "parent-instance", ExecutionId = "parent-execution" },
			},
			Tags = new Dictionary<string, string> { ["env"] = "test" },
		};

		string json = JsonSerializer.Serialize(started, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("ParentOrchestration", document.RootElement.GetProperty("parentInstance").GetProperty("name").GetString());
		Assert.Equal("test", document.RootElement.GetProperty("tags").GetProperty("env").GetString());
		Assert.False(document.RootElement.TryGetProperty("parent", out _), "the renamed property must not leak its own name onto the wire.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsParentAndTagsWhenNotASubWorkflow()
	{
		ExecutionStartedRecord started = new() { EventId = 1, Input = """{"input":true}""" };

		string json = JsonSerializer.Serialize(started, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("parentInstance", out _));
		Assert.False(document.RootElement.TryGetProperty("tags", out _));
		Assert.False(document.RootElement.TryGetProperty("rewoundFromExecutionIds", out _));
		Assert.False(document.RootElement.TryGetProperty("rerunFromExecutionIds", out _));
		Assert.False(document.RootElement.TryGetProperty("guidSeed", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAStoredHistoryEvent_KeepsTheExecutionsItWasRewoundFrom()
	{
		ExecutionStartedRecord started = new() { EventId = -1, RewoundFromExecutionIds = ["exec-1", "exec-2"] };

		string json = JsonPayloadSerializer.Default.Serialize(started)!;
		ExecutionStartedRecord read = Assert.IsType<ExecutionStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Contains("\"rewoundFromExecutionIds\":[\"exec-1\",\"exec-2\"]", json, StringComparison.Ordinal);
		Assert.Equal(["exec-1", "exec-2"], read.RewoundFromExecutionIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAStoredHistoryEvent_KeepsWhatARunAgainRecordsOnItsStart()
	{
		ExecutionStartedRecord started = new() { EventId = -1, RerunFromExecutionIds = ["exec-1"], GuidSeed = "exec-1" };

		string json = JsonPayloadSerializer.Default.Serialize(started)!;
		ExecutionStartedRecord read = Assert.IsType<ExecutionStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Equal(["exec-1"], read.RerunFromExecutionIds);
		Assert.Equal("exec-1", read.GuidSeed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAStoredHistoryEvent_KeepsThatTheInstanceIsHidden()
	{
		ExecutionStartedRecord started = new() { EventId = -1, IsHidden = true };

		string json = JsonPayloadSerializer.Default.Serialize(started)!;
		ExecutionStartedRecord read = Assert.IsType<ExecutionStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Contains("\"isHidden\":true", json, StringComparison.Ordinal);
		Assert.True(read.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsIsHiddenWhenFalse()
	{
		string json = JsonPayloadSerializer.Default.Serialize(new ExecutionStartedRecord { EventId = -1 })!;

		Assert.DoesNotContain("isHidden", json, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_ARecordWithoutTheFlag_IsNotHidden()
	{
		string json = File.ReadAllText(Path.Combine(GoldBull.Workflow.Serializing.WireFormatGoldenTests._goldensDirectory, "ExecutionStartedEvent.json"));

		ExecutionStartedRecord read = Assert.IsType<ExecutionStartedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.False(read.IsHidden);
	}
}
