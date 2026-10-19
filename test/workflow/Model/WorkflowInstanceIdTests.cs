// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowInstanceId"/>'s wire shape under a plain camelCase <see cref="JsonSerializerOptions"/>
/// matches what the goldens pin for the equivalent nested object (see e.g.
/// <c>test/workflow/Goldens/WorkflowMessage.json</c>'s <c>orchestrationInstance</c> object) — <c>instanceId</c>/
/// <c>executionId</c> are already the camelCase form of this type's property names, so no
/// <c>[JsonPropertyName]</c> pin is needed on this type itself (only the *property that references it* needs one,
/// see <see cref="WorkflowMessageTests"/>/<see cref="WorkflowSnapshotTests"/>).
/// </summary>
public sealed class WorkflowInstanceIdTests
{
	private static readonly JsonSerializerOptions _options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ProducesCamelCaseInstanceIdAndExecutionId()
	{
		WorkflowInstanceId instance = new() { InstanceId = "golden-instance", ExecutionId = "golden-execution" };

		string json = JsonSerializer.Serialize(instance, _options);

		Assert.Equal("""{"instanceId":"golden-instance","executionId":"golden-execution"}""", json);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_RoundTripsBothFields()
	{
		WorkflowInstanceId instance = JsonSerializer.Deserialize<WorkflowInstanceId>(
			"""{"instanceId":"golden-instance","executionId":"golden-execution"}""", _options)!;

		Assert.Equal("golden-instance", instance.InstanceId);
		Assert.Equal("golden-execution", instance.ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExecutionId_IsOptional_ForInstanceOnlyAddressing()
	{
		// Terminate/suspend/resume/raise-event address an instance by InstanceId alone, leaving the storage
		// provider to resolve whichever execution is currently running — ExecutionId must be constructible as null.
		WorkflowInstanceId instance = new() { InstanceId = "golden-instance" };

		Assert.Null(instance.ExecutionId);
	}
}
