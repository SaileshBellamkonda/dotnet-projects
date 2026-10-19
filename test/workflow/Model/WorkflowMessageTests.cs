// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowMessage"/>'s own wire shape matches the golden
/// (<c>test/workflow/Goldens/WorkflowMessage.json</c>): <c>event</c>/<c>orchestrationInstance</c>/<c>sequenceNumber</c>.
/// Uses a minimal test-only <see cref="WorkflowEvent"/> subtype for <see cref="WorkflowMessage.Event"/> — the
/// polymorphic converter that picks the right concrete type from <c>eventType</c> is covered by
/// <c>WorkflowEventJsonConverterTests</c>; this class only proves the wrapper's own properties are wire-correct.
/// </summary>
public sealed class WorkflowMessageTests
{
	private static readonly JsonSerializerOptions _options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesTheGoldenPinnedFieldNames()
	{
		WorkflowMessage message = new()
		{
			Event = new TestWorkflowEvent { EventId = 1 },
			Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
			SequenceNumber = 42,
		};

		string json = JsonSerializer.Serialize(message, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.True(document.RootElement.TryGetProperty("event", out _));
		Assert.Equal("golden-instance", document.RootElement.GetProperty("orchestrationInstance").GetProperty("instanceId").GetString());
		Assert.Equal(42, document.RootElement.GetProperty("sequenceNumber").GetInt64());
		Assert.False(document.RootElement.TryGetProperty("instance", out _), "the renamed property must not leak its own name onto the wire.");
	}

	private sealed class TestWorkflowEvent : WorkflowEvent
	{
		public override WorkflowEventType EventType => WorkflowEventType.TurnStarted;
	}
}
