// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="ParentWorkflowInfo"/>'s wire shape matches the golden's <c>parentInstance</c> object
/// (<c>test/workflow/Goldens/WorkflowSnapshot.json</c>). <see cref="ParentWorkflowInfo.Instance"/>
/// needs an explicit <c>[JsonPropertyName("orchestrationInstance")]</c> pin to keep the wire field name.
/// </summary>
public sealed class ParentWorkflowInfoTests
{
	private static readonly JsonSerializerOptions _options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesTheGoldenPinnedFieldNames()
	{
		ParentWorkflowInfo parent = new()
		{
			Name = "ParentOrchestration",
			Version = "1.0",
			TaskScheduleId = 3,
			Instance = new WorkflowInstanceId { InstanceId = "golden-parent-instance", ExecutionId = "golden-parent-execution" },
		};

		string json = JsonSerializer.Serialize(parent, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("ParentOrchestration", document.RootElement.GetProperty("name").GetString());
		Assert.Equal("1.0", document.RootElement.GetProperty("version").GetString());
		Assert.Equal(3, document.RootElement.GetProperty("taskScheduleId").GetInt32());
		Assert.Equal("golden-parent-instance", document.RootElement.GetProperty("orchestrationInstance").GetProperty("instanceId").GetString());
		Assert.False(document.RootElement.TryGetProperty("instance", out _), "the renamed property must not leak its own name onto the wire.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_ReadsTheOrchestrationInstanceFieldIntoInstance()
	{
		ParentWorkflowInfo parent = JsonSerializer.Deserialize<ParentWorkflowInfo>(
			"""{"name":"ParentOrchestration","version":"1.0","taskScheduleId":3,"orchestrationInstance":{"instanceId":"golden-parent-instance","executionId":"golden-parent-execution"}}""",
			_options)!;

		Assert.Equal("golden-parent-instance", parent.Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NameAndVersion_AreOptional_WhenTheSchemaDoesNotPersistThem()
	{
		// WORKFLOW.EXECUTIONS persists only the parent's instance/execution/task-scheduled linkage, not its
		// registered name/version, so a ParentWorkflowInfo reconstructed from storage must tolerate both being null.
		ParentWorkflowInfo parent = new()
		{
			TaskScheduleId = 3,
			Instance = new WorkflowInstanceId { InstanceId = "golden-parent-instance", ExecutionId = "golden-parent-execution" },
		};

		Assert.Null(parent.Name);
		Assert.Null(parent.Version);
	}
}
