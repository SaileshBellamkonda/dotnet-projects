// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowSnapshot"/>'s wire shape matches the golden
/// (<c>test/workflow/Goldens/WorkflowSnapshot.json</c>). Three properties are deliberate renames from the
/// reference (<c>OrchestrationInstance</c>→<see cref="WorkflowSnapshot.Instance"/>,
/// <c>ParentInstance</c>→<see cref="WorkflowSnapshot.Parent"/>, <c>OrchestrationStatus</c>→
/// <see cref="WorkflowSnapshot.Status"/>) and each carries an explicit <c>[JsonPropertyName]</c> pin reproducing
/// the golden's original field name — every other property already camelCases to the golden's field name with no
/// pin needed.
/// </summary>
public sealed class WorkflowSnapshotTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
		Converters = { new JsonStringEnumConverter() },
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesTheGoldenPinnedFieldNamesForRenamedProperties()
	{
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
			Parent = new ParentWorkflowInfo
			{
				Name = "ParentOrchestration",
				Version = "1.0",
				TaskScheduleId = 3,
				Instance = new WorkflowInstanceId { InstanceId = "golden-parent-instance", ExecutionId = "golden-parent-execution" },
			},
			Name = "GoldenTestOrchestration",
			Version = "1.0",
			Tags = new Dictionary<string, string> { ["env"] = "golden", ["owner"] = "phase-2a" },
			Status = WorkflowStatus.Completed,
			CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			CompletedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			Input = """{"in":1}""",
			Output = """{"ok":true}""",
		};

		string json = JsonSerializer.Serialize(snapshot, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("golden-instance", document.RootElement.GetProperty("orchestrationInstance").GetProperty("instanceId").GetString());
		Assert.Equal("ParentOrchestration", document.RootElement.GetProperty("parentInstance").GetProperty("name").GetString());
		Assert.Equal("Completed", document.RootElement.GetProperty("orchestrationStatus").GetString());
		Assert.False(document.RootElement.TryGetProperty("instance", out _), "the renamed property must not leak its own name onto the wire.");
		Assert.False(document.RootElement.TryGetProperty("parent", out _), "the renamed property must not leak its own name onto the wire.");
		Assert.False(document.RootElement.TryGetProperty("status", out _), "the renamed property must not leak its own name onto the wire.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Wire_AHiddenSnapshot_WritesTheFlagAndReadsItBack()
	{
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
			Name = "N",
			Status = WorkflowStatus.Running,
			IsHidden = true,
		};

		string json = JsonSerializer.Serialize(snapshot, WorkflowJson.Wire);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.True(document.RootElement.GetProperty("isHidden").GetBoolean());
		Assert.True(JsonSerializer.Deserialize<WorkflowSnapshot>(json, WorkflowJson.Wire)!.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Wire_AVisibleSnapshot_WritesNoHiddenFlag()
	{
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
			Name = "N",
			Status = WorkflowStatus.Running,
		};

		string json = JsonSerializer.Serialize(snapshot, WorkflowJson.Wire);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("isHidden", out _));
		Assert.False(JsonSerializer.Deserialize<WorkflowSnapshot>(json, WorkflowJson.Wire)!.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CompletedTime_IsNullableForAStillRunningWorkflow()
	{
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
			Name = "N",
			Status = WorkflowStatus.Running,
			CreatedTime = DateTime.UtcNow,
			LastUpdatedTime = DateTime.UtcNow,
		};

		Assert.Null(snapshot.CompletedTime);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesTheGoldenPinnedFieldNameForCustomStatus()
	{
		// CustomStatus is the workflow's free-form,
		// user-set status, pinned to wire name "status" — distinct from this type's own Status (the lifecycle
		// enum, pinned to "orchestrationStatus").
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
			Name = "N",
			Status = WorkflowStatus.Running,
			CustomStatus = "50% complete",
			FailureDetails = new FailureDetails("System.InvalidOperationException", "boom"),
			CreatedTime = DateTime.UtcNow,
			LastUpdatedTime = DateTime.UtcNow,
		};

		string json = JsonSerializer.Serialize(snapshot, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("50% complete", document.RootElement.GetProperty("status").GetString());
		Assert.Equal("System.InvalidOperationException", document.RootElement.GetProperty("failureDetails").GetProperty("errorType").GetString());
		Assert.False(document.RootElement.TryGetProperty("customStatus", out _), "the renamed property must not leak its own name onto the wire.");
	}
}
