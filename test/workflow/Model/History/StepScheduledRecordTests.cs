// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the <see cref="StepScheduledRecord.Tags"/> property the workflow dispatcher needs to carry a step's
/// queryable key/value tags forward onto its work item — this field does not appear in the golden
/// (<c>test/workflow/Goldens/StepScheduledEvent.json</c> was captured from a fixture that left it unset), so
/// its wire shape is asserted directly here rather than via golden comparison. The golden does carry
/// <see cref="StepScheduledRecord.Attempt"/>, so what is asserted here is that its absence stays absent.
/// </summary>
public sealed class StepScheduledRecordTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_IncludesTagsWhenSet()
	{
		StepScheduledRecord scheduled = new()
		{
			EventId = 4,
			Name = "SomeActivity",
			Tags = new Dictionary<string, string> { ["env"] = "test" },
		};

		string json = JsonSerializer.Serialize(scheduled, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("test", document.RootElement.GetProperty("tags").GetProperty("env").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsTagsWhenNotSet()
	{
		StepScheduledRecord scheduled = new() { EventId = 4, Name = "SomeActivity" };

		string json = JsonSerializer.Serialize(scheduled, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("tags", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAStoredHistoryEvent_KeepsTheAttemptNumberAndOmitsAMissingOne()
	{
		StepScheduledRecord retried = new() { EventId = 4, Name = "SomeActivity", Attempt = 3 };
		StepScheduledRecord plain = new() { EventId = 4, Name = "SomeActivity" };

		string retriedJson = JsonPayloadSerializer.Default.Serialize(retried)!;
		string plainJson = JsonPayloadSerializer.Default.Serialize(plain)!;

		Assert.Equal(3, Assert.IsType<StepScheduledRecord>(JsonPayloadSerializer.Default.Deserialize(retriedJson, typeof(WorkflowEvent))).Attempt);
		Assert.DoesNotContain("attempt", plainJson, StringComparison.Ordinal);
		Assert.Null(Assert.IsType<StepScheduledRecord>(JsonPayloadSerializer.Default.Deserialize(plainJson, typeof(WorkflowEvent))).Attempt);
	}
}
